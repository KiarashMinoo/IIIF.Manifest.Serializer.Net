using IIIF.Manifests.Serializer.Viewer.Skia;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Passes a drag to the overlay that wants it.
/// </summary>
/// <param name="getContext">What is on display; null if there is nothing.</param>
/// <param name="repaint">Draws the overlays again.</param>
internal sealed class OverlayDrag(Func<OverlayContext?> getContext, Action repaint)
{
    private IInteractiveOverlay? _overlay;

    /// <summary>
    ///     Whether the pointer that is pressed belongs to an overlay. Also true after <see cref="Cancel" />, because the rest
    ///     of that drag isn't meant for the content either.
    /// </summary>
    public bool IsHeld { get; private set; }

    /// <summary>Asks the overlays, the topmost one first.</summary>
    public bool Begin(IEnumerable<IViewerOverlay> overlays, double x, double y)
    {
        Cancel();
        IsHeld = false;
        if (getContext() is not { } context) return false;

        _overlay = overlays.OfType<IInteractiveOverlay>().Reverse().FirstOrDefault(overlay => overlay.BeginDrag(context, x, y));
        if (_overlay is null) return false;

        IsHeld = true;
        repaint();
        return true;
    }

    public void Move(double x, double y)
    {
        if (_overlay is null || getContext() is not { } context) return;

        _overlay.Drag(context, x, y);
        repaint();
    }

    /// <summary>The pointer was released.</summary>
    /// <param name="x">Horizontal position.</param>
    /// <param name="y">Vertical position.</param>
    /// <param name="releasePointer">Called before the overlay, which may raise an event whose handler opens a dialog.</param>
    public void End(double x, double y, Action? releasePointer = null)
    {
        if (getContext() is not { } context)
        {
            Release();
            releasePointer?.Invoke();
            return;
        }

        var overlay = _overlay;
        _overlay = null; // the handler may also show another page
        IsHeld = false;
        releasePointer?.Invoke();
        if (overlay is null) return;

        overlay.EndDrag(context, x, y);
        repaint();
    }

    /// <summary>Takes the drag away from the overlay.</summary>
    public void Cancel()
    {
        if (_overlay is not { } overlay) return;

        _overlay = null;
        overlay.CancelDrag();
        repaint();
    }

    /// <summary>Takes the drag away from the overlay, and the pointer is no longer pressed or is now meant for the content.</summary>
    public void Release()
    {
        Cancel();
        IsHeld = false;
    }
}
