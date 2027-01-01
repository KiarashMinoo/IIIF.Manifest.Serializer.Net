using IIIF.Manifests.Serializer.Nodes;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     A canvas and where it goes in a <see cref="CanvasView" />.
/// </summary>
/// <param name="Canvas">The canvas.</param>
/// <param name="Index">Position in <see cref="CanvasNavigator.Canvases" />.</param>
/// <param name="Bounds">
///     The area the canvas fills, in the view's content coordinates. Canvases that are shown together are
///     scaled to the same height, or width when they are stacked, so this can differ from the canvas size.
/// </param>
public sealed record CanvasPlacement(Canvas Canvas, int Index, ContentRegion Bounds)
{
    /// <summary>
    ///     Converts a region of the canvas, e.g. <see cref="CanvasTarget.Region" />, to the view's content
    ///     coordinates.
    /// </summary>
    public ContentRegion ToContent(ContentRegion canvasRegion)
    {
        var size = CanvasGeometry.GetSize(Canvas);
        var scaleX = Bounds.Width / size.Width;
        var scaleY = Bounds.Height / size.Height;
        return new ContentRegion(
            Bounds.X + canvasRegion.X * scaleX,
            Bounds.Y + canvasRegion.Y * scaleY,
            canvasRegion.Width * scaleX,
            canvasRegion.Height * scaleY);
    }

    /// <summary>
    ///     Converts a point in the view's content coordinates to a point on the canvas, e.g. to find what was clicked.
    /// </summary>
    public ContentPoint ToCanvas(ContentPoint contentPoint)
    {
        var size = CanvasGeometry.GetSize(Canvas);
        return new ContentPoint(
            (contentPoint.X - Bounds.X) * size.Width / Bounds.Width,
            (contentPoint.Y - Bounds.Y) * size.Height / Bounds.Height);
    }
}
