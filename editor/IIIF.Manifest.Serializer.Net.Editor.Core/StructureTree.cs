using IIIF.Manifests.Serializer.Nodes;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     The outline of a document: collections, manifests, canvases with their annotation pages and annotations, and
///     ranges. It has a single node at the top, which is the document itself.
/// </summary>
public sealed class StructureTree : ResourceTree
{
    private readonly Collection? _collection;
    private readonly Manifest? _manifest;

    /// <summary>Creates the outline of a manifest.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="selection">The selection to share with other views; by default, the tree has its own.</param>
    public StructureTree(Manifest manifest, SelectionModel? selection = null) : base(manifest, selection)
    {
        _manifest = manifest;
        Refresh();
        Root.IsExpanded = true;
    }

    /// <summary>Creates the outline of a collection.</summary>
    /// <param name="collection">The collection.</param>
    /// <param name="selection">The selection to share with other views; by default, the tree has its own.</param>
    public StructureTree(Collection collection, SelectionModel? selection = null) : base(collection, selection)
    {
        _collection = collection;
        Refresh();
        Root.IsExpanded = true;
    }

    /// <summary>The node of the document.</summary>
    public ResourceNode Root => Nodes[0];

    private protected override void AddRoots(TreeUpdate update)
    {
        if (_manifest is not null) update.AddRoots([_manifest], null);
        else update.AddRoots([_collection!], null);
    }
}
