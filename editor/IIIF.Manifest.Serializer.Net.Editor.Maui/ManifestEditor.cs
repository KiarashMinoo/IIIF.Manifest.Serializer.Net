using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Maui;
using Manifest = IIIF.Manifests.Serializer.Nodes.Manifest;

namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>
///     Shows a manifest for editing: its images, the tree of its resources, and an <see cref="Inspector" /> that the
///     application provides, with one selection for all of them. They are side by side in wide windows, and tabs in narrow
///     ones, such as on phones. Put it into an <see cref="EditorToolbar" /> to have the commands around it.
/// </summary>
/// <remarks>
///     Call <see cref="AppBuilderExtensions.UseIiifViewer" /> in <c>MauiProgram</c>. The editor listens to the manifest. Set
///     <see cref="Manifest" /> to null when a manifest is used for longer than its editor.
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

    /// <summary>Identifies <see cref="Manifest" />.</summary>
    public static readonly BindableProperty ManifestProperty = BindableProperty.Create(
        nameof(Manifest), typeof(Manifest), typeof(ManifestEditor), propertyChanged: (b, _, _) => ((ManifestEditor)b).OnManifestChanged());

    /// <summary>Identifies <see cref="Inspector" />.</summary>
    public static readonly BindableProperty InspectorProperty = BindableProperty.Create(
        nameof(Inspector), typeof(View), typeof(ManifestEditor), propertyChanged: (b, _, value) => ((ManifestEditor)b).OnInspectorChanged((View?)value));

    /// <summary>Identifies <see cref="Texts" />.</summary>
    public static readonly BindableProperty TextsProperty = BindableProperty.Create(
        nameof(Texts), typeof(ManifestEditorTexts), typeof(ManifestEditor), new ManifestEditorTexts(), validateValue: (_, value) => value is not null,
        propertyChanged: (b, _, _) => ((ManifestEditor)b).UpdateLayout());

    private readonly Grid _layout = new();
    private readonly ScrollView _tabs;
    private readonly ContentView _inspectorHost = new();
    private readonly Button[] _tabButtons;
    private double _width;
    private ContentPoint? _lastPoint;

    /// <summary>Creates an editor without a manifest.</summary>
    public ManifestEditor()
    {
        Viewer = new IiifManifestViewer();
        Viewer.ContentTapped += OnContentTapped;
        Tree = new TreeList();
        Tree.NodeSelected += OnNodeSelected;
        Selection.Changed += (_, _) => UpdateHighlights();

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
        UpdateLayout();
    }

    internal enum Tab
    {
        Canvas,
        Structure,
        Inspector
    }

    /// <summary>The manifest to edit.</summary>
    public Manifest? Manifest
    {
        get => (Manifest?)GetValue(ManifestProperty);
        set => SetValue(ManifestProperty, value);
    }

    /// <summary>A view for the properties of the selected resource. Bind it to <see cref="Selection" />.</summary>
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

    /// <summary>The selected resources.</summary>
    public SelectionModel Selection { get; } = new();

    /// <summary>The viewer with the images, e.g. for its <see cref="IiifManifestViewer.Connection" /> and its commands.</summary>
    public IiifManifestViewer Viewer { get; }

    internal TreeList Tree { get; }

    internal Tab CurrentTab { get; private set; }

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

    private void OnManifestChanged()
    {
        (Tree.Tree as IDisposable)?.Dispose();
        Selection.Clear();
        _lastPoint = null;
        Tree.Tree = Manifest is null ? null : new StructureTree(Manifest, Selection);
        Viewer.Manifest = Manifest;
    }

    private void OnInspectorChanged(View? value)
    {
        _inspectorHost.Content = value;
        if (value is null && CurrentTab == Tab.Inspector) CurrentTab = Tab.Canvas;
        UpdateLayout();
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
        if (node.Target is not { } target || !Viewer.GoTo(target)) return;

        // Otherwise the view stays zoomed in on what was opened before.
        if (target.Region is null) Viewer.FitToView();
        Show(Tab.Canvas);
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
        var hasInspector = Inspector is not null;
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
