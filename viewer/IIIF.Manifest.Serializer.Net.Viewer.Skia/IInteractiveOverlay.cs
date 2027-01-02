namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     An overlay that the user can drag on, e.g. to draw a shape. While a drag belongs to it, the content doesn't move, and
///     the viewer reports no click or tap. The viewer draws its overlays again after each of these calls.
/// </summary>
/// <remarks>
///     Called on the UI thread. Positions are in the same screen pixels as in <see cref="IViewerOverlay.Paint" />, and can be
///     outside the view.
/// </remarks>
public interface IInteractiveOverlay : IViewerOverlay
{
    /// <summary>
    ///     The left mouse button, a finger, or a pen was pressed. If there are several overlays, the topmost one is asked
    ///     first.
    /// </summary>
    /// <returns>Whether the drag belongs to this overlay. Otherwise, it moves the content as usual.</returns>
    bool BeginDrag(OverlayContext context, double x, double y);

    /// <summary>The pointer has moved. The user may also have zoomed in the meantime.</summary>
    void Drag(OverlayContext context, double x, double y);

    /// <summary>The pointer was released.</summary>
    void EndDrag(OverlayContext context, double x, double y);

    /// <summary>
    ///     The drag won't be finished, e.g. because another page is shown, or a second finger was put down for zooming.
    /// </summary>
    void CancelDrag();
}
