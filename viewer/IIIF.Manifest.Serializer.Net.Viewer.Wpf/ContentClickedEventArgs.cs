namespace IIIF.Manifests.Serializer.Viewer.Wpf;

/// <summary>
///     A click on the canvases of an <see cref="IiifManifestViewer" />.
/// </summary>
public sealed class ContentClickedEventArgs(CanvasView view, ContentPoint point, double scale) : EventArgs
{
    /// <summary>The canvases on screen.</summary>
    public CanvasView View { get; } = view;

    /// <summary>The position in the content coordinates of <see cref="View" />. It can be beside the canvases.</summary>
    public ContentPoint Point { get; } = point;

    /// <summary>Device-independent units per content unit, for turning distances on screen into content units.</summary>
    public double Scale { get; } = scale;
}
