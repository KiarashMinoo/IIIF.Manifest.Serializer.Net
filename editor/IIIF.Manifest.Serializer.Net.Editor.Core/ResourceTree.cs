using System.Collections.ObjectModel;
using System.ComponentModel;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Shared;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     A bindable tree of the resources in a document. It follows every change of the document, no matter who makes
///     it. Items that leave the document are removed from the selection. Not thread-safe: change the document on the UI
///     thread while a tree shows it.
/// </summary>
public abstract class ResourceTree : IDisposable
{
    private readonly INotifyPropertyChanged _document;
    private readonly ObservableCollection<ResourceNode> _rootNodes = [];
    private Dictionary<IBaseItem, ResourceNode> _nodes = [];
    private HashSet<IBaseItem> _selected;

    private protected ResourceTree(INotifyPropertyChanged document, SelectionModel? selection)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        Selection = selection ?? new SelectionModel();
        Nodes = new ReadOnlyObservableCollection<ResourceNode>(_rootNodes);

        _selected = [.. Selection.Items];
        Selection.Changed += OnSelectionChanged;
        _document.PropertyChanged += OnDocumentChanged;
    }

    /// <summary>The nodes at the top.</summary>
    public ReadOnlyObservableCollection<ResourceNode> Nodes { get; }

    /// <summary>The selection, which can be shared with other views of the document.</summary>
    public SelectionModel Selection { get; }

    /// <summary>Returns the node of an item, or null if the item isn't in the tree.</summary>
    public ResourceNode? Find(IBaseItem item)
    {
        return _nodes.GetValueOrDefault(item);
    }

    /// <summary>Expands the nodes above an item, so that it can be seen, e.g. after it was clicked on the canvas.</summary>
    /// <returns>The node of the item, or null if the item isn't in the tree.</returns>
    public ResourceNode? Reveal(IBaseItem item)
    {
        var node = Find(item);
        for (var parent = node?.Parent; parent is not null; parent = parent.Parent) parent.IsExpanded = true;
        return node;
    }

    /// <summary>Stops following the document and the selection.</summary>
    public void Dispose()
    {
        Selection.Changed -= OnSelectionChanged;
        _document.PropertyChanged -= OnDocumentChanged;
    }

    private protected abstract void AddRoots(TreeUpdate update);

    /// <summary>
    ///     Compares the tree with the document. Changes of any resource arrive here through the events of the
    ///     document, which don't tell what exactly has changed.
    /// </summary>
    private protected void Refresh()
    {
        var update = new TreeUpdate(this);
        AddRoots(update);

        var removed = _nodes.Keys.Where(x => !update.Nodes.ContainsKey(x)).ToHashSet();
        _nodes = update.Nodes;
        if (removed.Count > 0) Selection.RemoveAll(removed.Contains);
    }

    private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        Refresh();
    }

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        var previous = _selected;
        _selected = [.. Selection.Items];
        previous.SymmetricExceptWith(_selected);
        foreach (var item in previous) Find(item)?.NotifySelectionChanged();
    }

    /// <summary>One pass over the document, which reuses the nodes of the previous one.</summary>
    private protected sealed class TreeUpdate(ResourceTree tree)
    {
        /// <summary>The nodes so far. Every item gets only one, which also ends circular references.</summary>
        public Dictionary<IBaseItem, ResourceNode> Nodes { get; } = [];

        public void AddRoots(IEnumerable<IBaseItem> entries, ManifestScope? scope)
        {
            SetNodes(tree._rootNodes, null, entries, scope);
        }

        /// <summary>
        ///     Returns the ranges that aren't part of another one. Has to be enumerated while the nodes are created: ranges
        ///     that only refer to each other in a circle are returned at the end, if they still have no node then.
        /// </summary>
        public IEnumerable<Structure> GetRootRanges(ManifestScope scope)
        {
            foreach (var range in scope.Manifest.Structures)
                if (!scope.IsLinked(range)) yield return range;

            foreach (var range in scope.Manifest.Structures)
                if (!Nodes.ContainsKey(range)) yield return range;
        }

        private void SetNodes(ObservableCollection<ResourceNode> target, ResourceNode? parent, IEnumerable<IBaseItem> entries, ManifestScope? scope)
        {
            var nodes = new List<ResourceNode>();
            foreach (var entry in entries)
            {
                var item = Resolve(entry, scope);
                if (Nodes.ContainsKey(item)) continue;

                var node = tree._nodes.GetValueOrDefault(item) ?? new ResourceNode(tree, item);
                Nodes.Add(item, node);
                nodes.Add(node);

                var childScope = item is Manifest manifest ? new ManifestScope(manifest) : scope;
                node.Update(parent, entry, childScope);
                SetNodes(node.ChildNodes, node, GetChildren(item, childScope), childScope);
            }

            Replace(target, nodes);
        }

        // A range that several others refer to is shown in the first one. In the others, it is only a reference.
        private IBaseItem Resolve(IBaseItem entry, ManifestScope? scope)
        {
            return entry is RangeReference && scope?.FindDefinition(entry.Id) is { } range && !Nodes.ContainsKey(range)
                ? range
                : entry;
        }

        private IEnumerable<IBaseItem> GetChildren(IBaseItem item, ManifestScope? scope)
        {
            return item switch
            {
                Collection x => x.Items,
                Manifest x => x.Items.Concat(GetRootRanges(scope!)),
                Canvas x => x.Items.Concat(x.Annotations),
                AnnotationPage x => x.Items,
                Structure x => x.Items,
                _ => []
            };
        }

        // Only touches what differs, so that bound controls keep their state.
        private static void Replace(ObservableCollection<ResourceNode> target, List<ResourceNode> nodes)
        {
            var kept = nodes.ToHashSet();
            for (var i = target.Count - 1; i >= 0; i--)
                if (!kept.Contains(target[i])) target.RemoveAt(i);

            for (var i = 0; i < nodes.Count; i++)
            {
                if (i < target.Count && target[i] == nodes[i]) continue;

                var index = target.IndexOf(nodes[i]);
                if (index < 0) target.Insert(i, nodes[i]);
                else target.Move(index, i);
            }
        }
    }
}
