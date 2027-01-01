using System.Collections.ObjectModel;
using System.ComponentModel;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     An entry of a <see cref="ResourceTree" />, for data binding. A node stays the same object for as long as its
///     item is in the tree, also when the item is moved.
/// </summary>
public sealed class ResourceNode : INotifyPropertyChanged
{
    private readonly ResourceTree _tree;
    private ManifestScope? _scope;

    internal ResourceNode(ResourceTree tree, IBaseItem item)
    {
        _tree = tree;
        Item = item;
        Entry = item;
        Children = new ReadOnlyObservableCollection<ResourceNode>(ChildNodes);
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    ///     The resource: a <see cref="Collection" />, <see cref="Manifest" />, <see cref="Canvas" />,
    ///     <see cref="AnnotationPage" />, <see cref="Annotation" />, or <see cref="Structure" /> (a range), or a
    ///     <see cref="CanvasReference" /> or <see cref="RangeReference" /> in a range.
    /// </summary>
    public IBaseItem Item { get; }

    /// <summary>
    ///     What the parent contains. That is <see cref="Item" />, except for a 2.x range that its parent refers to by
    ///     id, where it is the <see cref="RangeReference" />.
    /// </summary>
    public IBaseItem Entry { get; private set; }

    /// <summary>The node above; null at the top.</summary>
    public ResourceNode? Parent { get; private set; }

    /// <summary>The nodes below.</summary>
    public ReadOnlyObservableCollection<ResourceNode> Children { get; }

    /// <summary>
    ///     The label in all its languages. References have the label of what they refer to. Empty if there is none; show
    ///     the id or type of <see cref="Item" /> then.
    /// </summary>
    public IReadOnlyList<Label> Label { get; private set; } = [];

    /// <summary>
    ///     Where to go when the node is opened: the canvas the item is, is on, or refers to. Null for other items.
    /// </summary>
    public CanvasTarget? Target
    {
        get
        {
            switch (Item)
            {
                case CanvasReference reference:
                    var (id, fragment) = CanvasGeometry.SplitFragment(reference.Id);
                    return new CanvasTarget(id, _scope?.FindCanvas(id) is { } target ? CanvasGeometry.ParseRegion(fragment, target) : null);
                case Canvas or AnnotationPage or Annotation:
                    var node = this;
                    while (node is not null && node.Item is not Canvas) node = node.Parent;
                    return node?.Item is Canvas canvas ? new CanvasTarget(canvas.Id, Item is Annotation annotation ? CanvasHitTester.FindRegion(annotation, canvas) : null) : null;
                default:
                    return null;
            }
        }
    }

    /// <summary>Whether the children are shown. Only the top of a <see cref="StructureTree" /> is expanded at first.</summary>
    public bool IsExpanded
    {
        get;
        set
        {
            if (field == value) return;

            field = value;
            Notify(nameof(IsExpanded));
        }
    }

    /// <summary>
    ///     Whether <see cref="Item" /> is in the tree's <see cref="ResourceTree.Selection" />. Setting it adds or removes
    ///     the item.
    /// </summary>
    public bool IsSelected
    {
        get => _tree.Selection.Contains(Item);
        set
        {
            if (value) _tree.Selection.Add(Item);
            else _tree.Selection.Remove(Item);
        }
    }

    internal ObservableCollection<ResourceNode> ChildNodes { get; } = [];

    internal void Update(ResourceNode? parent, IBaseItem entry, ManifestScope? scope)
    {
        _scope = scope;

        if (Parent != parent)
        {
            Parent = parent;
            Notify(nameof(Parent));
        }

        if (Entry != entry)
        {
            Entry = entry;
            Notify(nameof(Entry));
        }

        // A copy, because the model changes its collection in place.
        var label = GetLabel(Item, scope).ToArray();
        if (label.Select(x => (x.Value, x.Language)).SequenceEqual(Label.Select(x => (x.Value, x.Language)))) return;

        Label = Array.AsReadOnly(label);
        Notify(nameof(Label));
    }

    internal void NotifySelectionChanged()
    {
        Notify(nameof(IsSelected));
    }

    private static IReadOnlyCollection<Label> GetLabel(IBaseItem? item, ManifestScope? scope)
    {
        return item switch
        {
            Collection x => x.Label,
            Manifest x => x.Label,
            Canvas x => x.Label,
            Structure x => x.Label,
            AnnotationPage x => x.Label,
            CanvasReference x => GetLabel(scope?.FindCanvas(x.Id), scope),
            RangeReference x => GetLabel(scope?.FindRange(x.Id), scope),
            _ => []
        };
    }

    private void Notify(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
