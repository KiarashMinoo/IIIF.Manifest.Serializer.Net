namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     What an <see cref="IViewerOverlay" /> is drawn above.
/// </summary>
/// <param name="View">The canvases on display.</param>
/// <param name="Viewport">What part of them is visible. Never empty.</param>
/// <param name="Density">Screen pixels per device-independent unit, for sizes that should look the same on every screen.</param>
public sealed record OverlayContext(CanvasView View, Viewport Viewport, double Density);
