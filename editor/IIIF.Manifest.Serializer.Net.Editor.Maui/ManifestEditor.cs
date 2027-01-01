using System.ComponentModel;
using System.Windows.Input;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Maui;
using Manifest = IIIF.Manifests.Serializer.Nodes.Manifest;

namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>
///     Shows a manifest for editing: its images, the tree of its resources, and the properties of what is selected. They are
///     side by side in wide windows, and tabs in narrow ones, such as on phones. Put it into an <see cref="EditorToolbar" /> to
///     have the commands around it.
/// </summary>
/// <remarks>
///     Call <see cref="AppBuilderExtensions.UseIiifViewer" /> in <c>MauiProgram</c>. The editor listens to the document. Set
///     <see cref="Document" /> to null when a document is used for longer than its editor.
/// </remarks>
public sealed class ManifestEditor : ContentView
{
    /// <summary>The width from which on the inspector has a column of its own.</summary>
    internal const double ThreeColumnsFrom = 1000;

    // In device-independent units.
    private const double Tolerance = 16;
    private const double PaneWidth = 300;

    // What the floating parts of an EditorToolbar cover in narrow windows: the capsule at the bottom, Save at the top end.
    private const double ToolbarHeight = 88;
    private const double SaveWidth = 104;

    private static readonly Lazy<IImageInfoProvider> DefaultInfoProvider = new(() =>
    {
        var client = new HttpClient();
        // Some servers refuse requests that don't name a client.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("IIIF.Manifest.Serializer.Net.Editor.Maui");
        return new HttpImageInfoProvider(client);
    });

    private static readonly BindablePropertyKey PropertiesPropertyKey = BindableProperty.CreateReadOnly(
        nameof(Properties), typeof(PropertyInspector), typeof(ManifestEditor), null);

    /// <summary>Identifies <see cref="Document" />.</summary>
    public static readonly BindableProperty DocumentProperty = BindableProperty.Create(
        nameof(Document), typeof(EditorDocument), typeof(ManifestEditor), validateValue: (_, value) => value is null or EditorDocument { Resource: Nodes.Manifest },
        propertyChanged: (b, old, value) => ((ManifestEditor)b).OnDocumentChanged((EditorDocument?)old, (EditorDocument?)value));

    /// <summary>Identifies <see cref="Properties" />.</summary>
    public static readonly BindableProperty PropertiesProperty = PropertiesPropertyKey.BindableProperty;

    /// <summary>Identifies <see cref="Inspector" />.</summary>
    public static readonly BindableProperty InspectorProperty = BindableProperty.Create(
        nameof(Inspector), typeof(View), typeof(ManifestEditor), propertyChanged: (b, _, value) => ((ManifestEditor)b).OnInspectorChanged((View?)value));

    /// <summary>Identifies <see cref="Texts" />.</summary>
    public static readonly BindableProperty TextsProperty = BindableProperty.Create(
        nameof(Texts), typeof(ManifestEditorTexts), typeof(ManifestEditor), new ManifestEditorTexts(), validateValue: (_, value) => value is not null,
        propertyChanged: (b, _, _) => ((ManifestEditor)b).OnTextsChanged());

    private readonly Grid _layout = new();
    private readonly ScrollView _tabs;
    private readonly ContentView _inspectorHost = new();
    private readonly Button[] _tabButtons;
    private readonly Command _addImageCommand;
    private readonly Command _validateCommand;
    private readonly Command _exportCommand;
    private double _width;
    private ContentPoint? _lastPoint;
    private bool _isRefreshQueued;
    private bool _isAddingImage;

    /// <summary>Creates an editor without a document.</summary>
    public ManifestEditor()
    {
        _addImageCommand = new Command(async () => await AddImageAsync(), () => Document is not null && !_isAddingImage);
        _validateCommand = new Command(ShowIssues, () => Document is not null);
        _exportCommand = new Command(async () => await ExportAsync(), () => Document is not null);
        Dialogs = new EditorDialogs(this);

        Viewer = new IiifManifestViewer();
        Viewer.ContentTapped += OnContentTapped;
        Tree = new TreeList();
        Tree.NodeSelected += OnNodeSelected;
        Selection.Changed += (_, _) => UpdateHighlights();

        Issues = new IssueList { GetName = GetName };
        Issues.IssueSelected += OnIssueSelected;
        Issues.Closed += (_, _) => ShowInspector();

        _tabButtons = [CreateTab(Tab.Canvas), CreateTab(Tab.Structure), CreateTab(Tab.Inspector)];
        var row = new HorizontalStackLayout { HeightRequest = 40 };
        foreach (var button in _tabButtons) row.Add(button);
        _tabs = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal, HorizontalScrollBarVisibility = ScrollBarVisibility.Never, HeightRequest = 40,
            Margin = new Thickness(16, 16, SaveWidth, 16), Content = row
        };

        _layout.Add(Viewer);
        _layout.Add(Tree);
        _layout.Add(_inspectorHost);
        _layout.Add(_tabs);
        Content = _layout;
        Inspector = new PropertyPanel();
    }

    internal enum Tab
    {
        Canvas,
        Structure,
        Inspector
    }

    /// <summary>
    ///     The manifest to edit, with its history. The documents of collections are ignored. The editor doesn't dispose it, and
    ///     tells the user when <see cref="EditorDocument.SaveCommand" /> fails.
    /// </summary>
    public EditorDocument? Document
    {
        get => (EditorDocument?)GetValue(DocumentProperty);
        set => SetValue(DocumentProperty, value);
    }

    /// <summary>The properties of the selected resource, for an <see cref="Inspector" /> of your own; null without a document.</summary>
    public PropertyInspector? Properties => (PropertyInspector?)GetValue(PropertiesProperty);

    /// <summary>
    ///     The view for the properties of the selected resource: by default, a <see cref="PropertyPanel" />. Bind another one to
    ///     <see cref="Properties" />. Without one, its column isn't there.
    /// </summary>
    public View? Inspector
    {
        get => (View?)GetValue(InspectorProperty);
        set => SetValue(InspectorProperty, value);
    }

    /// <summary>The texts, for translating them.</summary>
    public ManifestEditorTexts Texts
    {
        get => (ManifestEditorTexts)GetValue(TextsProperty);
        set => SetValue(TextsProperty, value);
    }

    /// <summary>
    ///     Puts a picked image file where viewers can load it, and returns its address. Without this, the editor asks the user
    ///     where the file will be published. Until the document is closed, it shows the picked file instead of downloading it.
    /// </summary>
    public Func<ImageFile, CancellationToken, Task<string>>? ImageUploader { get; set; }

    /// <summary>Fetches the <c>info.json</c> of image services that are added; by default over HTTP, without signing in.</summary>
    public IImageInfoProvider? ImageInfoProvider { get; set; }

    /// <summary>Asks for an image, and adds a canvas with it after the selected one, or else at the end.</summary>
    public ICommand AddImageCommand => _addImageCommand;

    /// <summary>Shows what the validator says about the document, in the place of <see cref="Inspector" />.</summary>
    public ICommand ValidateCommand => _validateCommand;

    /// <summary>Lets the user save or send the document as a file. It doesn't count as saved.</summary>
    public ICommand ExportCommand => _exportCommand;

    /// <summary>The selected resources.</summary>
    public SelectionModel Selection { get; } = new();

    /// <summary>The viewer with the images, e.g. for its <see cref="IiifManifestViewer.Connection" /> and its commands.</summary>
    public IiifManifestViewer Viewer { get; }

    internal TreeList Tree { get; }

    internal IssueList Issues { get; }

    internal EditorDialogs Dialogs { get; set; }

    internal bool IsShowingIssues { get; private set; }

    internal Tab CurrentTab { get; private set; }

    private Manifest? Manifest => (Manifest?)Document?.Resource;

    internal IReadOnlyList<Button> TabButtons => _tabButtons;

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0 || GetColumns(width) == GetColumns(_width)) return;

        _width = width;
        UpdateLayout();
    }

    private static int GetColumns(double width)
    {
        return width < EditorToolbar.WideFrom ? 1 : width < ThreeColumnsFrom ? 2 : 3;
    }

    private void OnDocumentChanged(EditorDocument? old, EditorDocument? value)
    {
        if (old is not null)
        {
            ((INotifyPropertyChanged)old.Resource).PropertyChanged -= OnResourceChanged;
            old.PropertyChanged -= OnDocumentPropertyChanged;
            old.SaveFailed -= OnSaveFailed;
        }

        Properties?.Dispose();
        (Tree.Tree as IDisposable)?.Dispose();
        Selection.Clear();
        _lastPoint = null;
        Viewer.LocalImages.Clear();

        Tree.Tree = Manifest is null ? null : new StructureTree(Manifest, Selection);
        Viewer.Manifest = Manifest;
        SetValue(PropertiesPropertyKey, value is null ? null : new PropertyInspector(value, Selection));
        if (Inspector is PropertyPanel panel) panel.Inspector = Properties;
        if (value is not null)
        {
            ((INotifyPropertyChanged)value.Resource).PropertyChanged += OnResourceChanged;
            value.PropertyChanged += OnDocumentPropertyChanged;
            value.SaveFailed += OnSaveFailed;
        }

        Issues.Update(value?.Issues ?? [], Texts);
        if (value is null) ShowInspector();
        _addImageCommand.ChangeCanExecute();
        _validateCommand.ChangeCanExecute();
        _exportCommand.ChangeCanExecute();
    }

    private void OnInspectorChanged(View? value)
    {
        if (value is PropertyPanel panel) panel.Inspector = Properties;
        UpdatePane();
    }

    private void OnTextsChanged()
    {
        // The initial values of the properties are set before the constructor runs.
        if (_tabButtons is null) return;

        Issues.Update(Document?.Issues ?? [], Texts);
        UpdateLayout();
    }

    // ---- Changes of the document

    // One step can raise many events, and what is in between isn't meant to be seen.
    private void OnResourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isRefreshQueued) return;

        _isRefreshQueued = true;
        Dispatcher.Dispatch(() =>
        {
            _isRefreshQueued = false;
            RefreshViewer();
        });
    }

    private void RefreshViewer()
    {
        Viewer.Refresh();
        UpdateHighlights();
    }

    private void OnDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EditorDocument.Issues)) Issues.Update(Document!.Issues, Texts);
    }

    private async void OnSaveFailed(object? sender, SaveFailedEventArgs e)
    {
        await Dialogs.ShowErrorAsync(Texts.SaveFailed, e.Exception.Message, Texts.Close);
    }

    // ---- Commands

    private async Task AddImageAsync()
    {
        if (_isAddingImage || Document is not { } document) return;

        _isAddingImage = true;
        _addImageCommand.ChangeCanExecute();
        try
        {
            var choice = await Dialogs.ChooseAsync(Texts.AddImage, Texts.Cancel, [Texts.FromPhotos, Texts.FromFile, Texts.FromService]);
            if (choice == Texts.FromPhotos) await AddFileAsync(document, await Dialogs.PickPhotoAsync());
            else if (choice == Texts.FromFile) await AddFileAsync(document, await Dialogs.PickFileAsync());
            else if (choice == Texts.FromService) await AddServiceAsync(document);
        }
        catch (OperationCanceledException)
        {
            // Nothing was added, as the user wanted.
        }
        catch (Exception exception)
        {
            // E.g. the user doesn't allow access to the photos, or the file has another format.
            await Dialogs.ShowErrorAsync(Texts.AddImageFailed, exception.Message, Texts.Close);
        }
        finally
        {
            _isAddingImage = false;
            _addImageCommand.ChangeCanExecute();
        }
    }

    private async Task AddFileAsync(EditorDocument document, ImageFile? file)
    {
        if (file is null) return;

        // Before the upload, so that nothing is uploaded in vain.
        using var stream = new MemoryStream(file.Data);
        _ = NewImage.FromFile(stream, file.Name);

        var url = ImageUploader is { } upload ? await upload(file, CancellationToken.None) : await AskForUrlAsync(Texts.FileUrl);
        if (url is null || Document != document) return;

        var image = NewImage.FromFile(stream, url);
        Viewer.LocalImages[image.Url] = file.Data;
        AddCanvas(document, image, System.IO.Path.GetFileNameWithoutExtension(file.Name));
    }

    private async Task AddServiceAsync(EditorDocument document)
    {
        if (await AskForUrlAsync(Texts.ServiceUrl) is not { } url) return;

        var image = await new ImageProbe(ImageInfoProvider ?? DefaultInfoProvider.Value).ProbeAsync(url);
        if (Document == document) AddCanvas(document, image, Uri.UnescapeDataString(image.ServiceId!.Split('/')[^1]));
    }

    private async Task<string?> AskForUrlAsync(string message)
    {
        var text = await Dialogs.AskForUrlAsync(Texts.AddImage, message, Texts.Accept, Texts.Cancel);
        if (text is null) return null;

        return Uri.TryCreate(text.Trim(), UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)
            ? url.AbsoluteUri
            : throw new ArgumentException(Texts.InvalidUrl);
    }

    private void AddCanvas(EditorDocument document, NewImage image, string label)
    {
        var manifest = (Manifest)document.Resource;
        var node = Selection.Current is { } current ? Tree.Tree!.Find(current) : null;
        while (node is not null && node.Item is not Nodes.Canvas) node = node.Parent;
        var index = node is null ? -1 : manifest.Items.ToList().IndexOf(node.Item);

        var canvas = image.CreateCanvas(manifest, new Serializer.Properties.Label(label));
        document.History.Execute(EditCommands.Insert(manifest, canvas, index < 0 ? null : index + 1));
        RefreshViewer();
        Open(canvas);
        Show(Tab.Canvas);
    }

    private async Task ExportAsync()
    {
        if (Document is not { } document) return;

        try
        {
            await Dialogs.ShareAsync(Texts.Export, "manifest.json", document.Serialize());
        }
        catch (Exception exception)
        {
            await Dialogs.ShowErrorAsync(Texts.ExportFailed, exception.Message, Texts.Close);
        }
    }

    private void ShowIssues()
    {
        IsShowingIssues = true;
        UpdatePane();
        Show(Tab.Inspector);
    }

    private void ShowInspector()
    {
        IsShowingIssues = false;
        UpdatePane();
    }

    private void UpdatePane()
    {
        _inspectorHost.Content = IsShowingIssues ? Issues : Inspector;
        if (_inspectorHost.Content is null && CurrentTab == Tab.Inspector) CurrentTab = Tab.Canvas;
        UpdateLayout();
    }

    private void OnIssueSelected(object? sender, ValidationIssue issue)
    {
        Open(issue.Resource);
        // Without an inspector, there is nothing to go back to.
        if (Inspector is not null) ShowInspector();
    }

    private string GetName(IBaseItem item)
    {
        return Tree.Tree?.Find(item) is { } node ? ResourceText.Get(node.Label, item) : item.Id;
    }

    // ---- Selection

    private void OnContentTapped(object? sender, ContentTappedEventArgs e)
    {
        var tolerance = Tolerance / e.Scale;
        var hits = e.View.HitTest(e.Point, tolerance);
        if (hits.Count == 0)
        {
            _lastPoint = null;
            Selection.Clear();
            return;
        }

        // Selects what lies below when the same place is tapped again.
        var index = _lastPoint is { } last && Math.Abs(last.X - e.Point.X) <= tolerance && Math.Abs(last.Y - e.Point.Y) <= tolerance && Selection.Current is { } current
            ? (FindIndex(hits, current) + 1) % hits.Count
            : 0;
        _lastPoint = e.Point;
        e.Handled = true;

        Selection.Select(hits[index].Item);
        if (Tree.Tree?.Find(hits[index].Item) is { } node) Tree.Reveal(node);
    }

    private static int FindIndex(IReadOnlyList<CanvasHit> hits, IBaseItem item)
    {
        for (var i = 0; i < hits.Count; i++)
            if (ReferenceEquals(hits[i].Item, item)) return i;

        return -1;
    }

    private void OnNodeSelected(object? sender, ResourceNode node)
    {
        _lastPoint = null;
        Selection.Select(node.Item);
        if (GoTo(node)) Show(Tab.Canvas);
    }

    /// <summary>Selects a resource and shows it in the tree and on the canvas.</summary>
    private void Open(IBaseItem item)
    {
        _lastPoint = null;
        Selection.Select(item);
        if (Tree.Tree?.Find(item) is not { } node) return;

        Tree.Reveal(node);
        GoTo(node);
    }

    private bool GoTo(ResourceNode node)
    {
        if (node.Target is not { } target || !Viewer.GoTo(target)) return false;

        // Otherwise the view stays zoomed in on what was opened before.
        if (target.Region is null) Viewer.FitToView();
        return true;
    }

    private void UpdateHighlights()
    {
        Viewer.Highlights = Selection.Items.Select(x => Tree.Tree?.Find(x)?.Target).OfType<CanvasTarget>().ToArray();
    }

    // ---- Layout

    internal void Show(Tab tab)
    {
        if (CurrentTab == tab) return;

        CurrentTab = tab;
        UpdateLayout();
        // Right after it is shown, the list still ignores scrolling.
        if (tab == Tab.Structure) Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(200), Tree.ScrollToSelection);
    }

    private Button CreateTab(Tab tab)
    {
        var button = new Button { CornerRadius = 20, HeightRequest = 40, Padding = new Thickness(10, 0), BorderWidth = 0 };
        button.Clicked += (_, _) => Show(tab);
        return button;
    }

    private void UpdateLayout()
    {
        // The initial values of the properties are set before the constructor runs.
        if (_tabButtons is null) return;

        var columns = GetColumns(_width);
        var hasInspector = _inspectorHost.Content is not null;
        _layout.RowDefinitions = [new RowDefinition(columns == 1 ? GridLength.Auto : GridLength.Star), new RowDefinition(columns == 2 && !hasInspector ? new GridLength(0) : GridLength.Star)];
        _layout.ColumnDefinitions = columns switch
        {
            1 => [new ColumnDefinition(GridLength.Star)],
            2 => [new ColumnDefinition(PaneWidth), new ColumnDefinition(GridLength.Star)],
            _ => [new ColumnDefinition(PaneWidth), new ColumnDefinition(GridLength.Star), new ColumnDefinition(hasInspector ? PaneWidth : 0)]
        };

        var endSpace = columns == 1 ? ToolbarHeight : 0;
        Tree.EndSpace = endSpace;
        _inspectorHost.Padding = Viewer.MessageMargin = new Thickness(0, 0, 0, endSpace);

        _tabs.IsVisible = columns == 1;
        switch (columns)
        {
            case 1:
                Place(Viewer, 1, 0, 1, CurrentTab == Tab.Canvas);
                Place(Tree, 1, 0, 1, CurrentTab == Tab.Structure);
                Place(_inspectorHost, 1, 0, 1, CurrentTab == Tab.Inspector);
                break;
            case 2:
                Place(Viewer, 0, 1, 2, true);
                Place(Tree, 0, 0, hasInspector ? 1 : 2, true);
                Place(_inspectorHost, 1, 0, 1, hasInspector);
                break;
            default:
                Place(Viewer, 0, 1, 2, true);
                Place(Tree, 0, 0, 2, true);
                Place(_inspectorHost, 0, 2, 2, hasInspector);
                break;
        }

        string[] texts = [Texts.Canvas, Texts.Structure, Texts.Inspector];
        for (var i = 0; i < _tabButtons.Length; i++)
        {
            var isCurrent = i == (int)CurrentTab;
            var button = _tabButtons[i];
            button.Text = texts[i];
            button.IsVisible = i != (int)Tab.Inspector || hasInspector;
            button.FontAttributes = isCurrent ? FontAttributes.Bold : FontAttributes.None;
            button.SetAppThemeColor(BackgroundColorProperty, isCurrent ? Color.FromArgb("#D3E3FD") : Colors.Transparent, isCurrent ? Color.FromArgb("#0842A0") : Colors.Transparent);
            button.SetAppThemeColor(Button.TextColorProperty, Color.FromArgb("#1F1F1F"), Color.FromArgb("#E3E3E3"));
        }

        static void Place(View view, int row, int column, int rowSpan, bool isVisible)
        {
            Grid.SetRow(view, row);
            Grid.SetColumn(view, column);
            Grid.SetRowSpan(view, rowSpan);
            view.IsVisible = isVisible;
        }
    }
}
