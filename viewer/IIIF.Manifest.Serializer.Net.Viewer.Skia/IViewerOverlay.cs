using SkiaSharp;

namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     Draws something above the images, such as a scale bar. Add it to the <c>Overlays</c> of a viewer control. This is how
///     other packages extend the viewers, which don't know them.
/// </summary>
public interface IViewerOverlay
{
    /// <summary>
    ///     Draws the overlay. Called on the UI thread every time the view is drawn, also during animations, so it has to be
    ///     fast. Changes to the clip and transformation of the surface are undone afterwards.
    /// </summary>
    /// <param name="surface">Where to draw, in screen pixels.</param>
    /// <param name="context">What is on display.</param>
    void Paint(SKCanvas surface, OverlayContext context);
}
