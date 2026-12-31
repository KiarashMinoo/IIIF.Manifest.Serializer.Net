using IIIF.Manifests.Serializer.Shared;

namespace IIIF.Manifests.Serializer.Viewer;

internal static class BehaviorExtensions
{
    /// <summary>
    ///     Checks the 3.0 <c>behavior</c> and the 2.x <c>viewingHint</c>, which the core SDK keeps apart when it
    ///     reads a 2.x document.
    /// </summary>
    public static bool HasBehavior<TNode>(this BaseNode<TNode> node, string value) where TNode : BaseNode<TNode>
    {
#pragma warning disable CS0618 // the 2.x value is available nowhere else
        return node.Behavior.Any(x => x.Value == value) || node.ViewingHint?.Value == value;
#pragma warning restore CS0618
    }
}
