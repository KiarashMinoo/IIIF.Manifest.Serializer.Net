using System.Collections.ObjectModel;

namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>
///     Shows a <see cref="ResourceTree" /> as an indented list of the nodes that are visible. MAUI has no tree view.
/// </summary>
internal sealed class TreeList : ContentView
{
    private readonly CollectionView _list;
    private readonly Dictionary<ResourceNode, TreeRow> _rowsByNode = [];
    private ResourceTree? _tree;
    private bool _isRefreshQueued;
    private bool _isSynchronizing;

    public TreeList()
    {
        _list = new CollectionView { ItemsSource = Rows, SelectionMode = SelectionMode.Single, ItemTemplate = new DataTemplate(CreateCell) };
        _list.SelectionChanged += (_, _) =>
        {
            if (!_isSynchronizing && _list.SelectedItem is TreeRow row) NodeSelected?.Invoke(this, row.Node);
        };
        Content = _list;
    }

    /// <summary>Raised when the user selects a node, or taps the one that is already selected. Can be raised twice for one tap.</summary>
    public event EventHandler<ResourceNode>? NodeSelected;

    public ObservableCollection<TreeRow> Rows { get; } = [];

    public CollectionView List => _list;

    /// <summary>Empty space after the last row, so that it can be scrolled clear of the floating toolbar.</summary>
    public double EndSpace
    {
        set => _list.Footer = value > 0 ? new BoxView { Color = Colors.Transparent, HeightRequest = value } : null;
    }

    public ResourceTree? Tree
    {
        get => _tree;
        set
        {
            if (_tree is not null) _tree.Selection.Changed -= OnSelectionChanged;
            _tree = value;
            if (_tree is not null) _tree.Selection.Changed += OnSelectionChanged;
            Refresh();
        }
    }

    /// <summary>Opens the nodes above an item and scrolls to it.</summary>
    public void Reveal(ResourceNode node)
    {
        _tree!.Reveal(node.Item);
        Refresh();
        if (IsVisible) _list.ScrollTo(_rowsByNode[node], position: ScrollToPosition.MakeVisible, animate: false);
    }

    /// <summary>Brings the rows in line with the tree. Rows that stay are kept, so the list doesn't lose its place.</summary>
    internal void Refresh()
    {
        var visible = new List<TreeRow>();
        foreach (var node in _tree?.Nodes ?? Enumerable.Empty<ResourceNode>()) Add(node, 0);

        var wanted = visible.ToHashSet();
        _isSynchronizing = true;
        try
        {
            for (var i = Rows.Count - 1; i >= 0; i--)
            {
                if (wanted.Contains(Rows[i])) continue;

                Rows[i].Dispose();
                _rowsByNode.Remove(Rows[i].Node);
                Rows.RemoveAt(i);
            }

            var present = Rows.ToHashSet();
            for (var i = 0; i < visible.Count; i++)
                if (!present.Contains(visible[i])) Rows.Insert(i, visible[i]);
                else if (Rows[i] != visible[i]) Rows.Move(Rows.IndexOf(visible[i]), i);
        }
        finally
        {
            _isSynchronizing = false;
        }

        SynchronizeSelection();

        void Add(ResourceNode node, int depth)
        {
            if (!_rowsByNode.TryGetValue(node, out var row)) _rowsByNode[node] = row = new TreeRow(node, depth, QueueRefresh);
            row.SetDepth(depth);
            visible.Add(row);
            if (!node.IsExpanded) return;

            foreach (var child in node.Children) Add(child, depth + 1);
        }
    }

    // One change of the document can raise many events.
    private void QueueRefresh()
    {
        if (_isRefreshQueued) return;

        _isRefreshQueued = true;
        Dispatcher.Dispatch(() =>
        {
            _isRefreshQueued = false;
            Refresh();
        });
    }

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        SynchronizeSelection();
    }

    private void SynchronizeSelection()
    {
        _isSynchronizing = true;
        try
        {
            _list.SelectedItem = _tree?.Selection.Current is { } item && _tree.Find(item) is { } node ? _rowsByNode.GetValueOrDefault(node) : null;
        }
        finally
        {
            _isSynchronizing = false;
        }
    }

    /// <summary>Scrolls to the selected row. A list that isn't visible ignores scrolling, so this is needed when it is shown.</summary>
    public void ScrollToSelection()
    {
        if (_list.SelectedItem is TreeRow row) _list.ScrollTo(row, position: ScrollToPosition.Start, animate: false);
    }

    internal void OnRowTapped(TreeRow row)
    {
        NodeSelected?.Invoke(this, row.Node);
    }

    private Grid CreateCell()
    {
        var arrow = new Button { BackgroundColor = Colors.Transparent, BorderWidth = 0, Padding = 0, WidthRequest = 44, HeightRequest = 44, FontSize = 16 };
        arrow.SetAppThemeColor(Button.TextColorProperty, Color.FromArgb("#1F1F1F"), Color.FromArgb("#E3E3E3"));
        arrow.SetBinding(Button.TextProperty, static (TreeRow x) => x.Arrow);
        arrow.SetBinding(IsVisibleProperty, static (TreeRow x) => x.HasChildren);
        arrow.SetBinding(SemanticProperties.DescriptionProperty, static (TreeRow x) => x.Text);
        arrow.Clicked += (_, _) =>
        {
            if (arrow.BindingContext is TreeRow row) row.Node.IsExpanded = !row.Node.IsExpanded;
        };

        var text = new Label { VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 };
        text.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb("#1F1F1F"), Color.FromArgb("#E3E3E3"));
        text.SetBinding(Label.TextProperty, static (TreeRow x) => x.Text);

        var row = new Grid { HeightRequest = 44, ColumnDefinitions = [new ColumnDefinition(44), new ColumnDefinition(GridLength.Star)] };
        row.Add(arrow);
        row.Add(text, 1);
        var cell = new Grid { Children = { row } };
        row.SetBinding(MarginProperty, static (TreeRow x) => x.Margin);

        // The list only reports a new selection, but a tap on the selected row also goes to its canvas.
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) =>
        {
            if (cell.BindingContext is TreeRow tapped) OnRowTapped(tapped);
        };
        cell.GestureRecognizers.Add(tap);
        return cell;
    }
}
