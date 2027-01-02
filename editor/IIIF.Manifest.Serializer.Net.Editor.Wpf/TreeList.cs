using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using IIIF.Manifests.Serializer.Shared;

namespace IIIF.Manifests.Serializer.Editor.Wpf;

/// <summary>
///     Shows a <see cref="ResourceTree" /> and its selection.
/// </summary>
internal sealed class TreeList : TreeView
{
    /// <summary>Whether the node of a row is selected.</summary>
    private static readonly DependencyProperty IsNodeSelectedProperty = DependencyProperty.RegisterAttached(
        "IsNodeSelected", typeof(bool), typeof(TreeList), new PropertyMetadata(false, (d, e) => d.SetCurrentValue(TreeViewItem.IsSelectedProperty, e.NewValue)));

    private ResourceTree? _tree;
    private TreeViewItem? _selectedItem;

    public TreeList()
    {
        SetResourceReference(StyleProperty, typeof(TreeView));
        BorderThickness = new Thickness(0);
        // Large manifests have thousands of canvases.
        VirtualizingPanel.SetIsVirtualizing(this, true);
        VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);

        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetValue(MarginProperty, new Thickness(2));
        text.SetBinding(TextBlock.TextProperty, CreateTextBinding());
        ItemTemplate = new HierarchicalDataTemplate(typeof(ResourceNode)) { ItemsSource = new Binding(nameof(ResourceNode.Children)), VisualTree = text };

        var style = new Style(typeof(TreeViewItem), (Style?)TryFindResource(typeof(TreeViewItem)));
        style.Setters.Add(new Setter(TreeViewItem.IsExpandedProperty, new Binding(nameof(ResourceNode.IsExpanded)) { Mode = BindingMode.TwoWay }));
        // Screen readers would otherwise read the name of the class.
        style.Setters.Add(new Setter(AutomationProperties.NameProperty, CreateTextBinding()));
        // IsSelected itself isn't bound. The control also selects rows by itself, e.g. the parent of one that is removed, which
        // must not get into the document's selection, and after that a one-way binding misses changes.
        style.Setters.Add(new Setter(IsNodeSelectedProperty, new Binding(nameof(ResourceNode.IsSelected)) { Mode = BindingMode.OneWay }));
        ItemContainerStyle = style;

        AddHandler(TreeViewItem.SelectedEvent, new RoutedEventHandler((_, e) => _selectedItem = (TreeViewItem)e.OriginalSource));
        Loaded += (_, _) => ScrollToSelection();
    }

    /// <summary>Raised when the user selects a node, or clicks the one that is already selected. Can be raised twice for one click.</summary>
    public event EventHandler<ResourceNode>? NodeSelected;

    public ResourceTree? Tree
    {
        get => _tree;
        set
        {
            _tree = value;
            ItemsSource = value?.Nodes;
        }
    }

    /// <summary>Opens the nodes above an item and scrolls to it.</summary>
    public void Reveal(ResourceNode node)
    {
        _tree!.Reveal(node.Item);
        if (IsLoaded) FindContainer(node)?.BringIntoView();
    }

    protected override void OnSelectedItemChanged(RoutedPropertyChangedEventArgs<object> e)
    {
        base.OnSelectedItemChanged(e);
        if (e.NewValue is not ResourceNode node || node.IsSelected) return;

        if (e.OldValue is ResourceNode old && !IsAttached(old))
        {
            // The selected node is being removed, and the control has chosen its parent. Nobody asked for that.
            Dispatcher.BeginInvoke(DispatcherPriority.DataBind, () =>
            {
                if (_selectedItem is { DataContext: ResourceNode parent }) _selectedItem.SetCurrentValue(TreeViewItem.IsSelectedProperty, parent.IsSelected);
            });
            return;
        }

        NodeSelected?.Invoke(this, node);
    }

    // The control only reports a new selection, but a click on the selected row also goes to its canvas. The arrows handle their clicks.
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        var source = e.OriginalSource as DependencyObject;
        while (source is not null and not TreeViewItem) source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
        if (source is TreeViewItem { DataContext: ResourceNode { IsSelected: true } node }) NodeSelected?.Invoke(this, node);
    }

    private static MultiBinding CreateTextBinding()
    {
        return new MultiBinding { Converter = new TextConverter(), Bindings = { new Binding(nameof(ResourceNode.Label)), new Binding(nameof(ResourceNode.Item)) } };
    }

    private bool IsAttached(ResourceNode node)
    {
        for (; node.Parent is { } parent; node = parent)
            if (!parent.Children.Contains(node)) return false;

        return _tree?.Nodes.Contains(node) == true;
    }

    private void ScrollToSelection()
    {
        if (_tree?.Selection.Current is { } item && _tree.Find(item) is { } node) Reveal(node);
    }

    /// <summary>Returns the row of a node whose parents are expanded. Creates it if it isn't on screen.</summary>
    internal TreeViewItem? FindContainer(ResourceNode node)
    {
        var owner = node.Parent is { } parent ? FindContainer(parent) : (ItemsControl)this;
        if (owner is null) return null;
        if (owner.ItemContainerGenerator.ContainerFromItem(node) is TreeViewItem existing) return existing;

        owner.ApplyTemplate();
        owner.UpdateLayout();
        var index = owner.Items.IndexOf(node);
        if (index < 0) return null;

        if (FindPanel(owner) is { } panel) panel.BringIndexIntoViewPublic(index);
        owner.UpdateLayout();
        return owner.ItemContainerGenerator.ContainerFromIndex(index) as TreeViewItem;
    }

    private static VirtualizingPanel? FindPanel(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is VirtualizingPanel panel) return panel;
            if (child is not TreeViewItem && FindPanel(child) is { } found) return found;
        }

        return null;
    }

    private sealed class TextConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
        {
            return values is [IReadOnlyCollection<Properties.Label> labels, IBaseItem item] ? ResourceText.Get(labels, item).ReplaceLineEndings(" ") : "";
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
