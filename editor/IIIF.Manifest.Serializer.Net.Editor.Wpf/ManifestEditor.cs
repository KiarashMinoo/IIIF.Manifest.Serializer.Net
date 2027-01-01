using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Wpf;
using Manifest = IIIF.Manifests.Serializer.Nodes.Manifest;

namespace IIIF.Manifests.Serializer.Editor.Wpf;

/// <summary>
///     Shows a manifest for editing: the tree of its resources, its images, and the properties of what is selected, side by
///     side. Put it into an <see cref="EditorToolbar" /> to have the commands above it.
/// </summary>
/// <remarks>
///     The editor listens to the document. Set <see cref="Document" /> to null when a document is used for longer than its
///     editor. Ctrl+Z, Ctrl+Y, and Ctrl+S work on the document, also in text fields.
/// </remarks>
// Built in code: XAML that is compiled can't name elements inside of controls that are compiled from XAML themselves.
public class ManifestEditor : UserControl
{
    // In device-independent units.
    private const double Tolerance = 6;
    private const double MinPaneWidth = 120;

    // Shares of the whole width, so that all of them fit into a small window. The splitters use numbers of this size.
    private static readonly GridLength PaneWidth = new(300, GridUnitType.Star);
    private static readonly GridLength ViewerWidth = new(600, GridUnitType.Star);

    private static readonly Lazy<IImageInfoProvider> DefaultInfoProvider = new(() =>
    {
        var client = new HttpClient();
        // Some servers refuse requests that don't name a client.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("IIIF.Manifest.Serializer.Net.Editor.Wpf");
        return new HttpImageInfoProvider(client);
    });

    private static readonly DependencyPropertyKey PropertiesPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(Properties), typeof(PropertyInspector), typeof(ManifestEditor), new PropertyMetadata(null));

    /// <summary>Identifies <see cref="Document" />.</summary>
    public static readonly DependencyProperty DocumentProperty = DependencyProperty.Register(
        nameof(Document), typeof(EditorDocument), typeof(ManifestEditor),
        new PropertyMetadata(null, (d, e) => ((ManifestEditor)d).OnDocumentChanged((EditorDocument?)e.OldValue, (EditorDocument?)e.NewValue),
            (_, value) => value is EditorDocument { Resource: Nodes.Manifest } ? value : null));

    /// <summary>Identifies <see cref="Properties" />.</summary>
    public static readonly DependencyProperty PropertiesProperty = PropertiesPropertyKey.DependencyProperty;

    /// <summary>Identifies <see cref="Inspector" />.</summary>
    public static readonly DependencyProperty InspectorProperty = DependencyProperty.Register(
        nameof(Inspector), typeof(UIElement), typeof(ManifestEditor), new PropertyMetadata(null, (d, _) => ((ManifestEditor)d).OnInspectorChanged()));

    /// <summary>Identifies <see cref="Texts" />.</summary>
    public static readonly DependencyProperty TextsProperty = DependencyProperty.Register(
        nameof(Texts), typeof(ManifestEditorTexts), typeof(ManifestEditor),
        new PropertyMetadata(new ManifestEditorTexts(), (d, _) => ((ManifestEditor)d).UpdateIssues()), x => x is not null);

    private readonly ColumnDefinition _inspectorColumn = new();
    private readonly GridSplitter _inspectorSplitter = CreateSplitter();
    private readonly Border _inspectorHost = new();
    private readonly Command _addImageCommand;
    private readonly Command _validateCommand;
    private readonly Command _exportCommand;
    private GridLength _inspectorWidth = PaneWidth;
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

        // So that it can take the focus from a field that is removed.
        Focusable = true;
        IsTabStop = false;
        FocusVisualStyle = null;
        Shortcuts.Add(this, ApplicationCommands.Undo, () => Document?.History.UndoCommand);
        Shortcuts.Add(this, ApplicationCommands.Redo, () => Document?.History.RedoCommand);
        // Without a writer, the application may have its own way to save.
        Shortcuts.Add(this, ApplicationCommands.Save, () => Document is { Writer: not null } document ? document.SaveCommand : null);

        Viewer = new IiifManifestViewer();
        Viewer.SetResourceReference(BackgroundProperty, SystemColors.AppWorkspaceBrushKey);
        Viewer.ContentClicked += OnContentClicked;
        Tree = new TreeList();
        Tree.NodeSelected += OnNodeSelected;
        Selection.Changed += (_, _) => UpdateHighlights();
        Issues = new IssueList { GetName = GetName };
        Issues.IssueSelected += OnIssueSelected;
        Issues.Closed += (_, _) => ShowInspector();

        var layout = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = PaneWidth, MinWidth = MinPaneWidth }, new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = ViewerWidth, MinWidth = MinPaneWidth }, new ColumnDefinition { Width = GridLength.Auto }, _inspectorColumn
            }
        };
        UIElement[] parts = [Tree, CreateSplitter(), Viewer, _inspectorSplitter, _inspectorHost];
        for (var i = 0; i < parts.Length; i++)
        {
            Grid.SetColumn(parts[i], i);
            layout.Children.Add(parts[i]);
        }

        Content = layout;
        SetCurrentValue(InspectorProperty, new PropertyPanel());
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
    ///     The element for the properties of the selected resource: by default, a <see cref="PropertyPanel" />. Bind another one
    ///     to <see cref="Properties" />. Without one, its column isn't there.
    /// </summary>
    public UIElement? Inspector
    {
        get => (UIElement?)GetValue(InspectorProperty);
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

    /// <summary>Lets the user write the document to a file. It doesn't count as saved.</summary>
    public ICommand ExportCommand => _exportCommand;

    /// <summary>The selected resources.</summary>
    public SelectionModel Selection { get; } = new();

    /// <summary>The viewer with the images, e.g. for its <see cref="IiifManifestViewer.Connection" /> and its commands.</summary>
    public IiifManifestViewer Viewer { get; }

    internal TreeList Tree { get; }

    internal IssueList Issues { get; }

    internal EditorDialogs Dialogs { get; set; }

    internal bool IsShowingIssues { get; private set; }

    private Manifest? Manifest => (Manifest?)Document?.Resource;

    /// <inheritdoc />
    protected override void OnIsKeyboardFocusWithinChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsKeyboardFocusWithinChanged(e);
        if (e.NewValue is true) return;

        // When the field with the focus is removed, e.g. by undoing, the window gets the focus, and the shortcuts would stop working.
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (IsVisible && Window.GetWindow(this) is { IsActive: true } window && (Keyboard.FocusedElement is null || Keyboard.FocusedElement == window)) Focus();
        });
    }

    private static GridSplitter CreateSplitter()
    {
        return new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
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
        Tree.Tree?.Dispose();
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

        UpdateIssues();
        if (value is null) ShowInspector();
        _addImageCommand.NotifyChanged();
        _validateCommand.NotifyChanged();
        _exportCommand.NotifyChanged();
    }

    private void OnInspectorChanged()
    {
        if (Inspector is PropertyPanel panel) panel.Inspector = Properties;
        UpdatePane();
    }

    // ---- Changes of the document

    // One step can raise many events, and what is in between isn't meant to be seen.
    private void OnResourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isRefreshQueued) return;

        _isRefreshQueued = true;
        Dispatcher.BeginInvoke(() =>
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
        if (e.PropertyName == nameof(EditorDocument.Issues)) UpdateIssues();
    }

    private void UpdateIssues()
    {
        Issues.Update(Document?.Issues ?? [], Texts);
    }

    private void OnSaveFailed(object? sender, SaveFailedEventArgs e)
    {
        Dialogs.ShowError(Texts.SaveFailed, e.Exception.Message);
    }

    // ---- Commands

    private async Task AddImageAsync()
    {
        if (_isAddingImage || Document is not { } document) return;

        _isAddingImage = true;
        _addImageCommand.NotifyChanged();
        try
        {
            var choice = await Dialogs.ChooseAsync([Texts.FromFile, Texts.FromService]);
            if (choice == Texts.FromFile) await AddFileAsync(document, await Dialogs.PickFileAsync(Texts.AddImage, Texts.ImageFiles));
            else if (choice == Texts.FromService) await AddServiceAsync(document);
        }
        catch (OperationCanceledException)
        {
            // Nothing was added, as the user wanted.
        }
        catch (Exception exception)
        {
            // E.g. the file has another format, or the server doesn't answer.
            Dialogs.ShowError(Texts.AddImageFailed, exception.Message);
        }
        finally
        {
            _isAddingImage = false;
            _addImageCommand.NotifyChanged();
        }
    }

    private async Task AddFileAsync(EditorDocument document, ImageFile? file)
    {
        if (file is null) return;

        // Before the upload, so that nothing is uploaded in vain.
        using var stream = new MemoryStream(file.Data);
        _ = NewImage.FromFile(stream, file.Name);

        var url = ImageUploader is { } upload ? await upload(file, CancellationToken.None) : AskForUrl(Texts.FileUrl);
        if (url is null || Document != document) return;

        var image = NewImage.FromFile(stream, url);
        Viewer.LocalImages[image.Url] = file.Data;
        AddCanvas(document, image, Path.GetFileNameWithoutExtension(file.Name));
    }

    private async Task AddServiceAsync(EditorDocument document)
    {
        if (AskForUrl(Texts.ServiceUrl) is not { } url) return;

        var image = await new ImageProbe(ImageInfoProvider ?? DefaultInfoProvider.Value).ProbeAsync(url);
        if (Document == document) AddCanvas(document, image, Uri.UnescapeDataString(image.ServiceId!.Split('/')[^1]));
    }

    private string? AskForUrl(string message)
    {
        var text = Dialogs.AskForUrl(Texts.AddImage, message, Texts.Accept, Texts.Cancel);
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
    }

    private async Task ExportAsync()
    {
        if (Document is not { } document) return;

        try
        {
            await Dialogs.ExportAsync(Texts.Export, "manifest.json", document.Serialize());
        }
        catch (Exception exception)
        {
            Dialogs.ShowError(Texts.ExportFailed, exception.Message);
        }
    }

    private void ShowIssues()
    {
        IsShowingIssues = true;
        UpdatePane();
    }

    private void ShowInspector()
    {
        IsShowingIssues = false;
        UpdatePane();
    }

    private void UpdatePane()
    {
        var wasVisible = _inspectorHost.Child is not null;
        _inspectorHost.Child = IsShowingIssues ? Issues : Inspector;
        var isVisible = _inspectorHost.Child is not null;
        _inspectorSplitter.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
        if (wasVisible == isVisible) return;

        // The splitter has changed the width, which has to be the same when the column comes back.
        if (wasVisible) _inspectorWidth = _inspectorColumn.Width;
        _inspectorColumn.MinWidth = isVisible ? MinPaneWidth : 0;
        _inspectorColumn.Width = isVisible ? _inspectorWidth : new GridLength(0);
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

    private void OnContentClicked(object? sender, ContentClickedEventArgs e)
    {
        var tolerance = Tolerance / e.Scale;
        var hits = e.View.HitTest(e.Point, tolerance);
        if (hits.Count == 0)
        {
            _lastPoint = null;
            Selection.Clear();
            return;
        }

        // Selects what lies below when the same place is clicked again.
        var index = _lastPoint is { } last && Math.Abs(last.X - e.Point.X) <= tolerance && Math.Abs(last.Y - e.Point.Y) <= tolerance && Selection.Current is { } current
            ? (FindIndex(hits, current) + 1) % hits.Count
            : 0;
        _lastPoint = e.Point;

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
        GoTo(node);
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

    private void GoTo(ResourceNode node)
    {
        if (node.Target is not { } target || !Viewer.GoTo(target)) return;

        // Otherwise the view stays zoomed in on what was opened before.
        if (target.Region is null) Viewer.FitToView();
    }

    private void UpdateHighlights()
    {
        Viewer.Highlights = Selection.Items.Select(x => Tree.Tree?.Find(x)?.Target).OfType<CanvasTarget>().ToArray();
    }

    private sealed class Command(Action execute, Func<bool> canExecute) : ICommand
    {
        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter)
        {
            return canExecute();
        }

        public void Execute(object? parameter)
        {
            execute();
        }

        public void NotifyChanged()
        {
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
