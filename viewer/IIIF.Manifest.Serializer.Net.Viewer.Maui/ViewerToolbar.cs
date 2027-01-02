using System.Globalization;
using Microsoft.Maui.Controls.Shapes;
using ViewingDirection = IIIF.Manifests.Serializer.Properties.ViewingDirection;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     Shows buttons for turning pages and zooming around a <see cref="Viewer" />, and its table of contents. In narrow
///     windows, such as on phones, the buttons float above the viewer, and the table of contents covers it until the user has
///     chosen an entry. In wider ones, the buttons are in a bar above the viewer, and the table of contents is beside it.
/// </summary>
/// <remarks>The toolbar needs no commands or bindings of its own, since it follows the viewer.</remarks>
[ContentProperty(nameof(Viewer))]
public sealed class ViewerToolbar : ContentView
{
    /// <summary>The width from which on the bar is above the viewer, the limit that Material Design uses for phones.</summary>
    internal const double WideFrom = 600;

    private const double ContentsWidth = 280;
    private const double BarMargin = 16;
    private const double RowHeight = 44;
    private const double Indentation = 20;

    /// <summary>Identifies <see cref="Viewer" />.</summary>
    public static readonly BindableProperty ViewerProperty = BindableProperty.Create(
        nameof(Viewer), typeof(IiifManifestViewer), typeof(ViewerToolbar),
        propertyChanged: (b, old, value) => ((ViewerToolbar)b).OnViewerChanged((IiifManifestViewer?)old, (IiifManifestViewer?)value));

    /// <summary>Identifies <see cref="IsContentsVisible" />.</summary>
    public static readonly BindableProperty IsContentsVisibleProperty = BindableProperty.Create(
        nameof(IsContentsVisible), typeof(bool), typeof(ViewerToolbar), false, BindingMode.TwoWay, propertyChanged: (b, _, _) => ((ViewerToolbar)b).Update());

    /// <summary>Identifies <see cref="Texts" />.</summary>
    public static readonly BindableProperty TextsProperty = BindableProperty.Create(
        nameof(Texts), typeof(ViewerToolbarTexts), typeof(ViewerToolbar), new ViewerToolbarTexts(), validateValue: (_, value) => value is not null,
        propertyChanged: (b, _, _) => ((ViewerToolbar)b).Update());

    private readonly Grid _layout = new()
    {
        RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)],
        ColumnDefinitions = [new ColumnDefinition(0), new ColumnDefinition(GridLength.Star)]
    };

    private CanvasNavigator? _navigator;
    private IReadOnlyList<ContentsItem> _entries = [];

    /// <summary>Creates a toolbar without a viewer.</summary>
    public ViewerToolbar()
    {
        Page = new Label { MinimumWidthRequest = 56, HorizontalTextAlignment = TextAlignment.Center, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.NoWrap };
        SetTextColor(Page);
        // In a right-to-left application, the arrows still point to where the pages are.
        Paging = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto)], FlowDirection = FlowDirection.LeftToRight };
        Paging.Add(Previous);
        Paging.Add(Page, 1);
        Paging.Add(Next, 2);

        Bar = new Border { Padding = 4, StrokeThickness = 0, Content = new HorizontalStackLayout { Spacing = 4, Children = { Contents, Paging, ZoomOut, ZoomIn, FitToView } } };
        Bar.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#F0F4F9"), Color.FromArgb("#282A2C"));
        Contents.Button.Command = new Command(() => IsContentsVisible = !IsContentsVisible);

        List = new CollectionView { SelectionMode = SelectionMode.Single, ItemTemplate = new DataTemplate(CreateRow) };
        List.SelectionChanged += (_, _) => Open(List.SelectedItem as ContentsItem);
        // The list has no background of its own on all platforms.
        ContentsPanel = new Grid { Children = { List } };
        ContentsPanel.SetAppThemeColor(BackgroundColorProperty, Colors.White, Color.FromArgb("#1E1F20"));

        Grid.SetColumnSpan(Bar, 2);
        _layout.Add(ContentsPanel, 0, 1);
        _layout.Add(Bar);
        Content = _layout;
        Update();
    }

    /// <summary>The viewer that the buttons belong to. It fills the space, and the floating buttons lie above it.</summary>
    public IiifManifestViewer? Viewer
    {
        get => (IiifManifestViewer?)GetValue(ViewerProperty);
        set => SetValue(ViewerProperty, value);
    }

    /// <summary>
    ///     Whether the table of contents is open. Binds two-way by default. Manifests without a table of contents don't show
    ///     one, nor the button for it.
    /// </summary>
    public bool IsContentsVisible
    {
        get => (bool)GetValue(IsContentsVisibleProperty);
        set => SetValue(IsContentsVisibleProperty, value);
    }

    /// <summary>The texts, for translating them.</summary>
    public ViewerToolbarTexts Texts
    {
        get => (ViewerToolbarTexts)GetValue(TextsProperty);
        set => SetValue(TextsProperty, value);
    }

    internal bool IsWide { get; private set; }

    internal Border Bar { get; }

    internal Grid Paging { get; }

    internal Label Page { get; }

    internal Grid ContentsPanel { get; }

    internal CollectionView List { get; }

    internal IconButton Contents { get; } = new("M9,6 H20 M9,12 H20 M9,18 H20 M4,6 H4.01 M4,12 H4.01 M4,18 H4.01");

    internal IconButton Previous { get; } = new("M15,5 L8,12 L15,19");

    internal IconButton Next { get; } = new("M9,5 L16,12 L9,19");

    internal IconButton ZoomOut { get; } = new("M17.5,10.5 A7,7 0 1 1 3.5,10.5 A7,7 0 1 1 17.5,10.5 M15.5,15.5 L21,21 M7.5,10.5 H13.5");

    internal IconButton ZoomIn { get; } = new("M17.5,10.5 A7,7 0 1 1 3.5,10.5 A7,7 0 1 1 17.5,10.5 M15.5,15.5 L21,21 M7.5,10.5 H13.5 M10.5,7.5 V13.5");

    internal IconButton FitToView { get; } = new("M4,9 V6 A2,2 0 0 1 6,4 H9 M15,4 H18 A2,2 0 0 1 20,6 V9 M20,15 V18 A2,2 0 0 1 18,20 H15 M9,20 H6 A2,2 0 0 1 4,18 V15");

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0 || IsWide == width >= WideFrom) return;

        IsWide = !IsWide;
        Update();
    }

    /// <summary>Goes to an entry of the table of contents. Called twice for a tap on an entry that wasn't selected.</summary>
    internal void Open(ContentsItem? entry)
    {
        if (entry?.Target is not { } target) return;

        Viewer?.GoTo(target);
        if (!IsWide) IsContentsVisible = false;
    }

    private void OnViewerChanged(IiifManifestViewer? old, IiifManifestViewer? value)
    {
        if (old is not null)
        {
            old.PositionChanged -= OnPositionChanged;
            old.FloatingSpace = 0;
            _layout.Remove(old);
        }

        if (value is not null)
        {
            value.PositionChanged += OnPositionChanged;
            Grid.SetRow(value, 1);
            Grid.SetColumn(value, 1);
            _layout.Insert(0, value); // below the buttons
        }

        Follow();
        Update();
    }

    private void OnPositionChanged(object? sender, EventArgs e)
    {
        Follow();
    }

    private void Follow()
    {
        var navigator = Viewer?.Navigator;
        if (_navigator != navigator)
        {
            _navigator = navigator;
            _entries = Viewer?.Manifest is { } manifest ? ContentsItem.Create(manifest.GetTableOfContents()).SelectMany(x => x.Flatten()).ToList() : [];
            List.SelectedItem = null;
            List.ItemsSource = _entries;
            Update();
        }

        UpdatePage();
    }

    private void UpdatePage()
    {
        Page.Text = _navigator?.CurrentCanvas is null ? string.Empty : string.Format(CultureInfo.CurrentCulture, Texts.Page, _navigator.CurrentIndex + 1, _navigator.Canvases.Count);
    }

    private void Update()
    {
        var showsContents = IsContentsVisible && _entries.Count > 0;
        Previous.Button.Command = Viewer?.PreviousCommand;
        Next.Button.Command = Viewer?.NextCommand;
        ZoomOut.Button.Command = Viewer?.ZoomOutCommand;
        ZoomIn.Button.Command = Viewer?.ZoomInCommand;
        FitToView.Button.Command = Viewer?.FitToViewCommand;
        Previous.SetText(Texts.Previous);
        Next.SetText(Texts.Next);
        ZoomOut.SetText(Texts.ZoomOut);
        ZoomIn.SetText(Texts.ZoomIn);
        FitToView.SetText(Texts.FitToView);
        Contents.SetText(showsContents ? Texts.HideContents : Texts.ShowContents);
        Contents.IsToggled = showsContents;
        Contents.IsVisible = _entries.Count > 0;
        // There is no space for them on a phone, where two fingers zoom.
        ZoomOut.IsVisible = ZoomIn.IsVisible = IsWide;
        UpdatePage();

        // In a right-to-left book, the next page is on the left.
        var isRightToLeft = _navigator?.ViewingDirection.Value == ViewingDirection.Rtl.Value;
        Previous.IsMirrored = Next.IsMirrored = isRightToLeft;
        Grid.SetColumn(Previous, isRightToLeft ? 2 : 0);
        Grid.SetColumn(Next, isRightToLeft ? 0 : 2);

        Bar.IsVisible = Viewer is not null;
        Grid.SetRow(Bar, IsWide ? 0 : 1);
        Bar.HorizontalOptions = IsWide ? LayoutOptions.Fill : LayoutOptions.Center;
        Bar.VerticalOptions = IsWide ? LayoutOptions.Fill : LayoutOptions.End;
        Bar.Margin = IsWide ? 0 : BarMargin;
        Bar.StrokeShape = new RoundRectangle { CornerRadius = IsWide ? 0 : 28 };
        Bar.Shadow = IsWide ? null! : new Shadow { Brush = Brush.Black, Opacity = 0.3f, Radius = 8, Offset = new Point(0, 2) };

        var floatingSpace = IsWide ? 0 : Previous.HeightRequest + Bar.Padding.VerticalThickness + 2 * BarMargin;
        if (Viewer is not null) Viewer.FloatingSpace = floatingSpace;
        ContentsPanel.IsVisible = showsContents;
        Grid.SetColumnSpan(ContentsPanel, IsWide ? 1 : 2);
        _layout.ColumnDefinitions[0].Width = IsWide && showsContents ? ContentsWidth : 0;
        // Lets the last row be scrolled clear of the floating bar.
        List.Footer = floatingSpace > 0 ? new BoxView { Color = Colors.Transparent, HeightRequest = floatingSpace } : null;
    }

    private Grid CreateRow()
    {
        var text = new Label { VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 };
        SetTextColor(text);
        var row = new Grid { HeightRequest = RowHeight, Children = { text } };
        row.BindingContextChanged += (_, _) =>
        {
            if (row.BindingContext is not ContentsItem entry) return;

            text.Text = entry.Text;
            SemanticProperties.SetDescription(row, entry.Text);
            text.Margin = new Thickness(16 + entry.Depth * Indentation, 0, 16, 0);
        };

        // The list only reports a new selection, but a tap on the selected row also goes there.
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => Open(row.BindingContext as ContentsItem);
        row.GestureRecognizers.Add(tap);
        return row;
    }

    private static void SetTextColor(Label label)
    {
        label.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb("#1F1F1F"), Color.FromArgb("#E3E3E3"));
    }
}
