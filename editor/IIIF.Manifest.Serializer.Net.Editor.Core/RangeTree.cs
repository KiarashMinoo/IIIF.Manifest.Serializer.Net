using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Shared;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     The ranges of a manifest and the canvases in them, for editing the table of contents. Unlike
///     <see cref="Viewer.TableOfContents" />, it has all ranges, also those a viewer would hide.
/// </summary>
/// <remarks>
///     Ranges can contain each other, as in 3.0, or refer to each other by id, as in 2.x. The tree looks the same for
///     both, and changes keep to what the manifest already uses. All indices are positions among the nodes of the tree.
/// </remarks>
public sealed class RangeTree : ResourceTree
{
    private readonly Manifest _manifest;
    private readonly EditHistory _history;

    // Remembered, because the last reference may be gone for a while, e.g. after moving the only linked range to the top.
    private bool _usesReferences;

    /// <summary>Creates the tree of a manifest's ranges.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="selection">The selection to share with other views; by default, the tree has its own.</param>
    /// <param name="history">Where to remember the changes made with this tree, for undoing them; by default, nowhere.</param>
    public RangeTree(Manifest manifest, SelectionModel? selection = null, EditHistory? history = null) : base(manifest, selection)
    {
        _manifest = manifest;
        _history = history ?? new EditHistory(0);
        Refresh();
    }

    /// <summary>Adds a range.</summary>
    /// <param name="range">A range with an id the manifest doesn't use for another one.</param>
    /// <param name="parent">The range to add it to; null for the top.</param>
    /// <param name="index">Its position there; by default, the end.</param>
    /// <returns>The new node.</returns>
    public ResourceNode Insert(Structure range, ResourceNode? parent = null, int? index = null)
    {
        if (range is null) throw new ArgumentNullException(nameof(range));

        var scope = new ManifestScope(_manifest);
        if (GetIds(range).Any(x => scope.FindRange(x) is not null)) throw new ArgumentException("The manifest already has a range with this id.", nameof(range));

        var container = GetContainer(parent);
        var position = GetEntryIndex(parent, GetSiblings(parent), index);
        Execute(container is null
            ? [InsertDefinition(range, position)]
            : _usesReferences
                ? [InsertDefinition(range), InsertEntry(container, new RangeReference(range.Id), position)]
                : [InsertEntry(container, range, position)]);

        return Find(range)!;
    }

    /// <summary>Adds a canvas, or a part of one, to a range.</summary>
    /// <param name="canvas">The id of the canvas, with a fragment such as <c>#xywh=0,0,100,100</c> for a part of it.</param>
    /// <param name="parent">The range to add it to.</param>
    /// <param name="index">Its position there; by default, the end.</param>
    /// <returns>The new node.</returns>
    public ResourceNode Insert(CanvasReference canvas, ResourceNode parent, int? index = null)
    {
        if (canvas is null) throw new ArgumentNullException(nameof(canvas));
        if (parent is null) throw new ArgumentNullException(nameof(parent));
        if (Find(canvas) is not null) throw new ArgumentException("The reference is already in the tree.", nameof(canvas));

        Execute([InsertEntry(GetContainer(parent)!, canvas, GetEntryIndex(parent, GetSiblings(parent), index))]);
        return Find(canvas)!;
    }

    /// <summary>
    ///     Removes a node with everything below it. Canvases stay in the manifest. Ranges below it that another range
    ///     refers to as well stay there, and references to the removed ranges are removed.
    /// </summary>
    public void Remove(ResourceNode node)
    {
        CheckNode(node, nameof(node));

        var container = GetContainer(node.Parent);
        Execute(node.Item is Structure range ? RemoveRange(range, node.Entry, container) : [RemoveEntry(container!, node.Entry)]);
    }

    // Each step sees what the ones before it left.
    private IEnumerable<IEditCommand> RemoveRange(Structure range, IBaseItem entry, Structure? container)
    {
        var scope = new ManifestScope(_manifest);
        var removed = scope.GetRangeAndDescendants(range).ToHashSet();
        HashSet<Structure> visited = [range];
        foreach (var other in _manifest.Structures.Where(x => !removed.Contains(x)))
            removed.ExceptWith(scope.GetRangeAndDescendants(other, visited));

        if (container is not null) yield return RemoveEntry(container, entry);
        foreach (var definition in _manifest.Structures.Where(removed.Contains).ToList()) yield return RemoveDefinition(definition);

        var remaining = new ManifestScope(_manifest);
        var removedIds = scope.Ranges.Select(x => x.Id).Where(x => remaining.FindRange(x) is null).ToHashSet();
        foreach (var other in remaining.Ranges)
            foreach (var reference in other.Items.OfType<RangeReference>().Where(x => removedIds.Contains(x.Id)).ToList())
                yield return RemoveEntry(other, reference);
    }

    /// <summary>
    ///     Whether a node can be moved to a range, or to the top if <paramref name="parent" /> is null, e.g. while it is
    ///     dragged. A range can't be moved into itself or a range below it. Only ranges can be at the top, and only
    ///     those no other range refers to, since they would still be shown there.
    /// </summary>
    public bool CanMove(ResourceNode node, ResourceNode? parent)
    {
        CheckNode(node, nameof(node));
        var scope = new ManifestScope(_manifest);
        if (parent is null)
            return node.Item is Structure && (node.Parent is null || !scope.Ranges.SelectMany(x => x.Items).OfType<RangeReference>()
                .Any(x => x != node.Entry && x.Id == node.Item.Id));

        CheckNode(parent, nameof(parent));
        if (parent.Item is not Structure target) return false;

        var range = node.Item as Structure ?? (node.Item is RangeReference ? scope.FindRange(node.Item.Id) : null);
        return range is null || !scope.GetRangeAndDescendants(range).Contains(target);
    }

    /// <summary>Moves a node with everything below it.</summary>
    /// <param name="node">The node to move.</param>
    /// <param name="parent">The range to move it to; null for the top.</param>
    /// <param name="index">Its position there after the move; by default, the end.</param>
    /// <exception cref="InvalidOperationException"><see cref="CanMove" /> is false.</exception>
    public void Move(ResourceNode node, ResourceNode? parent, int? index = null)
    {
        if (!CanMove(node, parent)) throw new InvalidOperationException("The node can't be moved there.");

        var source = GetContainer(node.Parent);
        var target = GetContainer(parent);
        var to = GetEntryIndex(parent, GetSiblings(parent).Where(x => x != node).ToList(), index);

        // In both places for a moment, rather than in neither: trees would take the range for removed.
        if (node.Parent == parent)
            Execute([MoveEntry(target, node.Entry, to)]);
        else if (target is null && node.Entry is RangeReference)
            Execute([MoveEntry(null, node.Item, to), RemoveEntry(source!, node.Entry)]);
        else if (target is null)
            Execute([InsertDefinition((Structure)node.Entry, to), RemoveEntry(source!, node.Entry)]);
        else if (source is not null)
            Execute([InsertEntry(target, node.Entry, to), RemoveEntry(source, node.Entry)]);
        else if (_usesReferences)
            Execute([InsertEntry(target, new RangeReference(node.Item.Id), to)]);
        else
            Execute([InsertEntry(target, node.Entry, to), RemoveDefinition((Structure)node.Entry)]);
    }

    private protected override void AddRoots(TreeUpdate update)
    {
        var scope = new ManifestScope(_manifest);
        _usesReferences |= scope.HasLinkedRanges;
        update.AddRoots(update.GetRootRanges(scope), scope);
    }

    private void Execute(IEnumerable<IEditCommand> steps)
    {
        _history.Execute(new EditGroup(steps));
    }

    private IEditCommand InsertDefinition(Structure range, int? index = null)
    {
        return ListEdit<Structure>.Insert(() => _manifest.Structures, range, index);
    }

    private IEditCommand RemoveDefinition(Structure range)
    {
        return ListEdit<Structure>.Remove(() => _manifest.Structures, range);
    }

    private static IEditCommand InsertEntry(Structure container, IBaseItem entry, int index)
    {
        return ListEdit<IBaseItem>.Insert(() => container.Items, entry, index);
    }

    private static IEditCommand RemoveEntry(Structure container, IBaseItem entry)
    {
        return ListEdit<IBaseItem>.Remove(() => container.Items, entry);
    }

    private IEditCommand MoveEntry(Structure? container, IBaseItem entry, int to)
    {
        var from = IndexOf(container is null ? _manifest.Structures : container.Items, entry);
        if (to > from) to--; // the position was found with the entry still in front of it

        return container is null
            ? ListEdit<Structure>.Move(() => _manifest.Structures, (Structure)entry, to)
            : ListEdit<IBaseItem>.Move(() => container.Items, entry, to);
    }

    private IReadOnlyList<ResourceNode> GetSiblings(ResourceNode? parent)
    {
        return parent is null ? Nodes : parent.Children;
    }

    // The top has fewer nodes than the manifest has ranges when these refer to each other by id.
    private int GetEntryIndex(ResourceNode? parent, IReadOnlyList<ResourceNode> siblings, int? index)
    {
        if (index < 0 || index > siblings.Count) throw new ArgumentOutOfRangeException(nameof(index));

        var entries = parent is null ? _manifest.Structures : ((Structure)parent.Item).Items;
        return index is { } position && position < siblings.Count ? IndexOf(entries, siblings[position].Entry) : entries.Count;
    }

    private Structure? GetContainer(ResourceNode? parent)
    {
        if (parent is null) return null;

        CheckNode(parent, nameof(parent));
        return parent.Item as Structure ?? throw new ArgumentException("Only ranges contain other nodes.", nameof(parent));
    }

    private void CheckNode(ResourceNode node, string parameterName)
    {
        if (node is null) throw new ArgumentNullException(parameterName);
        if (Find(node.Item) != node) throw new ArgumentException("The node isn't in this tree.", parameterName);
    }

    private static IEnumerable<string> GetIds(Structure range)
    {
        return range.Items.OfType<Structure>().SelectMany(GetIds).Prepend(range.Id);
    }

    private static int IndexOf(IEnumerable<IBaseItem> entries, IBaseItem entry)
    {
        return entries.ToList().IndexOf(entry);
    }
}
