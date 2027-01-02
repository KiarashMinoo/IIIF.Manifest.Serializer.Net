using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using IIIF.Manifests.Serializer.Properties;

namespace IIIF.Manifests.Serializer.Viewer.Wpf;

/// <summary>
///     Shows a bar above an <see cref="IiifManifestViewer" />, its content, with buttons for turning pages and zooming, and
///     the table of contents beside it.
/// </summary>
/// <remarks>
///     The bar needs no commands or bindings of its own, since it follows the viewer. It is hidden while the content isn't an
///     <see cref="IiifManifestViewer" />.
/// </remarks>
public class ViewerToolbar : ContentControl
{
    /// <summary>Identifies <see cref="IsContentsVisible" />.</summary>
    public static readonly DependencyProperty IsContentsVisibleProperty = DependencyProperty.Register(
        nameof(IsContentsVisible), typeof(bool), typeof(ViewerToolbar),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((ViewerToolbar)d).UpdateContents()));

    /// <summary>Identifies <see cref="Texts" />.</summary>
    public static readonly DependencyProperty TextsProperty = DependencyProperty.Register(
        nameof(Texts), typeof(ViewerToolbarTexts), typeof(ViewerToolbar),
        new PropertyMetadata(new ViewerToolbarTexts(), (d, _) => ((ViewerToolbar)d).UpdatePage()), x => x is not null);

    private CanvasNavigator? _navigator;
    private IReadOnlyList<ContentsItem> _contents = [];
    private GridLength _contentsWidth = new(260);

    // Parts of the template; null before it is applied.
    private ToolBar? _bar;
    private UIElement? _contentsButton;
    private FrameworkElement? _paging;
    private ContentControl? _page;
    private ColumnDefinition? _contentsColumn;
    private UIElement? _splitter;
    private TreeView? _tree;

    static ViewerToolbar()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(ViewerToolbar), new FrameworkPropertyMetadata(typeof(ViewerToolbar)));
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

    private IiifManifestViewer? Viewer => Content as IiifManifestViewer;

    /// <inheritdoc />
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (_tree is not null)
        {
            _tree.SelectedItemChanged -= OnEntrySelected;
            _tree.MouseLeftButtonUp -= OnEntryClicked;
            _tree.KeyDown -= OnContentsKeyDown;
        }

        _bar = GetTemplateChild("Bar") as ToolBar;
        _contentsButton = GetTemplateChild("ContentsButton") as UIElement;
        _paging = GetTemplateChild("Paging") as FrameworkElement;
        _page = GetTemplateChild("Page") as ContentControl;
        _contentsColumn = GetTemplateChild("ContentsColumn") as ColumnDefinition;
        _splitter = GetTemplateChild("Splitter") as UIElement;
        _tree = GetTemplateChild("Contents") as TreeView;
        if (_tree is not null)
        {
            _tree.SelectedItemChanged += OnEntrySelected;
            _tree.MouseLeftButtonUp += OnEntryClicked;
            _tree.KeyDown += OnContentsKeyDown;
        }

        // The bar always shows the button of its overflow menu, also when the menu is empty.
        _bar?.ApplyTemplate();
        if (_bar?.Template?.FindName("OverflowGrid", _bar) is FrameworkElement menu)
            menu.SetBinding(VisibilityProperty, new Binding(nameof(ToolBar.HasOverflowItems)) { Source = _bar, Converter = new BooleanToVisibilityConverter() });

        UpdatePage();
        UpdateContents();
    }

    /// <inheritdoc />
    protected override void OnContentChanged(object oldContent, object newContent)
    {
        if (oldContent is IiifManifestViewer old) old.PositionChanged -= OnPositionChanged;
        if (newContent is IiifManifestViewer viewer) viewer.PositionChanged += OnPositionChanged;
        base.OnContentChanged(oldContent, newContent);
        Follow();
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
            _contents = Viewer?.Manifest is { } manifest ? ContentsItem.Create(manifest.GetTableOfContents()) : [];
            UpdateContents();
        }

        UpdatePage();
    }

    private void UpdatePage()
    {
        if (_bar is not null) _bar.Visibility = Viewer is null ? Visibility.Collapsed : Visibility.Visible;
        // This mirrors the arrows, too. In a right-to-left book, the next page is on the left, whatever the application's direction.
        if (_paging is not null) _paging.FlowDirection = _navigator?.ViewingDirection.Value == ViewingDirection.Rtl.Value ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        if (_page is not null)
            _page.Content = _navigator?.CurrentCanvas is null ? string.Empty : string.Format(CultureInfo.CurrentCulture, Texts.Page, _navigator.CurrentIndex + 1, _navigator.Canvases.Count);
    }

    private void UpdateContents()
    {
        var hasContents = _contents.Count > 0;
        var isVisible = hasContents && IsContentsVisible;
        if (_contentsButton is not null) _contentsButton.Visibility = hasContents ? Visibility.Visible : Visibility.Collapsed;
        if (_tree is not null)
        {
            if (_tree.ItemsSource != _contents) _tree.ItemsSource = _contents;
            _tree.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        if (_splitter is not null) _splitter.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
        if (_contentsColumn is null) return;

        // The user can change the width with the splitter.
        if (!isVisible && _contentsColumn.Width.Value > 0) _contentsWidth = _contentsColumn.Width;
        _contentsColumn.Width = isVisible ? _contentsWidth : new GridLength(0);
    }

    private void OnEntrySelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        Open(e.NewValue);
    }

    // The tree only reports a new selection, but a click on the selected entry also goes there.
    private void OnEntryClicked(object sender, MouseButtonEventArgs e)
    {
        var element = e.OriginalSource as DependencyObject;
        while (element is Visual and not (TreeViewItem or ToggleButton)) element = VisualTreeHelper.GetParent(element);
        if (element is TreeViewItem { IsSelected: true } item) Open(item.DataContext);
    }

    private void OnContentsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;

        Open(_tree!.SelectedItem);
        e.Handled = true;
    }

    private void Open(object? entry)
    {
        if (entry is ContentsItem { Target: { } target }) Viewer?.GoTo(target);
    }
}
