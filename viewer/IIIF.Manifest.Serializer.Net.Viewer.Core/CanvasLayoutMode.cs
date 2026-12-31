namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     How the canvases of a manifest are presented.
/// </summary>
public enum CanvasLayoutMode
{
    /// <summary>One canvas at a time. The default, also used for <c>unordered</c>.</summary>
    Individuals,

    /// <summary>Two facing pages at a time, as in an open book.</summary>
    Paged,

    /// <summary>All canvases stitched together, as in a scroll.</summary>
    Continuous
}
