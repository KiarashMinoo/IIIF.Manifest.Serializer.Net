using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using IIIF.Manifests.Serializer.Viewer.Skia;

namespace IIIF.Manifests.Serializer.Viewer.Wpf;

public partial class IiifManifestViewer
{
    private const double ZoomStep = 1.25;

    // In device-independent units.
    private const double KeyboardStep = 80;

    // In device pixels.
    private Point _startPosition;
    private Point _lastPosition;
    private bool _isDragging;
    private bool _wasCoasting;
    private bool _isCoasting;
    private TimeSpan? _lastFrame;

    private readonly OverlayDrag _overlayDrag;

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return;

        // Handled even at the edge or on the last page. Otherwise the focus would move to another control there.
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Left:
                Pan(KeyboardStep, 0);
                break;
            case Key.Right:
                Pan(-KeyboardStep, 0);
                break;
            case Key.Up:
                Pan(0, KeyboardStep);
                break;
            case Key.Down:
                Pan(0, -KeyboardStep);
                break;
            case Key.PageDown:
                GoToNext();
                break;
            case Key.PageUp:
                GoToPrevious();
                break;
            case Key.Add or Key.OemPlus:
                ZoomBy(ZoomStep);
                break;
            case Key.Subtract or Key.OemMinus:
                ZoomBy(1 / ZoomStep);
                break;
            case Key.D0 or Key.NumPad0:
                FitToView();
                break;
            default:
                e.Handled = false;
                break;
        }
    }

    private void Pan(double deltaX, double deltaY)
    {
        var dpi = VisualTreeHelper.GetDpi(Surface);
        _panZoom.Pan(deltaX * dpi.DpiScaleX, deltaY * dpi.DpiScaleY);
        FollowScroll();
    }

    /// <summary>Zooms at a position in device-independent units, relative to the surface.</summary>
    internal void Zoom(int wheelDelta, Point position)
    {
        var pixels = ToPixels(position);
        _panZoom.ZoomAt(Math.Pow(ZoomStep, (double)wheelDelta / Mouse.MouseWheelDeltaForOneLine), pixels.X, pixels.Y);
        FollowScroll();
    }

    internal void BeginDrag(Point position, TimeSpan time)
    {
        _startPosition = _lastPosition = ToPixels(position);
        _isDragging = false;
        if (_overlayDrag.Begin(Overlays, _startPosition.X, _startPosition.Y))
        {
            _panZoom.Stop();
            return;
        }

        _wasCoasting = _panZoom.Phase == PanZoomPhase.Coasting;
        _panZoom.BeginInteraction(time);
    }

    internal void Drag(Point position, TimeSpan time)
    {
        var pixels = ToPixels(position);
        if (_overlayDrag.IsHeld)
        {
            _lastPosition = pixels;
            _overlayDrag.Move(pixels.X, pixels.Y);
            return;
        }

        // Hands aren't steady, so a click can come with small movements.
        var tolerance = ToPixels(new Point(SystemParameters.MinimumHorizontalDragDistance, SystemParameters.MinimumVerticalDragDistance));
        if (!_isDragging && Math.Abs(pixels.X - _startPosition.X) < tolerance.X && Math.Abs(pixels.Y - _startPosition.Y) < tolerance.Y) return;

        _isDragging = true;
        // Turning the page with the keyboard ends the gesture, but the button is still down.
        if (_panZoom.Phase != PanZoomPhase.Interacting) _panZoom.BeginInteraction(time);
        _panZoom.Drag(pixels.X - _lastPosition.X, pixels.Y - _lastPosition.Y, time);
        _lastPosition = pixels;
        FollowScroll();
    }

    internal void EndDrag(TimeSpan time)
    {
        if (_overlayDrag.IsHeld)
        {
            _overlayDrag.End(_lastPosition.X, _lastPosition.Y, Surface.ReleaseMouseCapture);
            return;
        }

        if (!_isDragging)
        {
            _panZoom.Stop();
            Surface.ReleaseMouseCapture(); // a handler may open a dialog
            if (!_wasCoasting && _view is not null && !_panZoom.Viewport.IsEmpty) ContentClicked?.Invoke(this, CreateClick(_view));
            return;
        }

        if (_panZoom.Phase == PanZoomPhase.Interacting) _panZoom.EndInteraction(time);
        if (_panZoom.Phase == PanZoomPhase.Coasting) StartCoasting();
    }

    private ContentClickedEventArgs CreateClick(CanvasView view)
    {
        var viewport = _panZoom.Viewport;
        return new ContentClickedEventArgs(view, viewport.ToContent(_startPosition.X, _startPosition.Y), viewport.Scale / VisualTreeHelper.GetDpi(Surface).DpiScaleX);
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        Zoom(e.Delta, e.GetPosition(Surface));
        e.Handled = true;
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        if (Surface.CaptureMouse()) BeginDrag(e.GetPosition(Surface), GetTime(e));
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (Surface.IsMouseCaptured) Drag(e.GetPosition(Surface), GetTime(e));
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!Surface.IsMouseCaptured) return;

        EndDrag(GetTime(e));
        Surface.ReleaseMouseCapture();
        e.Handled = true;
    }

    // Also raised when another window takes the mouse in the middle of a drag.
    private void OnLostMouseCapture(object sender, MouseEventArgs e)
    {
        _overlayDrag.Release();
        if (_panZoom.Phase == PanZoomPhase.Interacting) _panZoom.Stop();
    }

    private void StartCoasting()
    {
        _lastFrame = null;
        if (_isCoasting) return;

        _isCoasting = true;
        CompositionTarget.Rendering += OnFrame;
    }

    // The event is static, so it would keep the control alive.
    private void StopCoasting()
    {
        if (!_isCoasting) return;

        _isCoasting = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var time = ((RenderingEventArgs)e).RenderingTime;
        var elapsed = time - (_lastFrame ?? time);
        _lastFrame = time;
        if (!_panZoom.Advance(elapsed)) StopCoasting();
        FollowScroll();
    }

    // The content is drawn in device pixels, while WPF reports device-independent units.
    private Point ToPixels(Point position)
    {
        var dpi = VisualTreeHelper.GetDpi(Surface);
        return new Point(position.X * dpi.DpiScaleX, position.Y * dpi.DpiScaleY);
    }

    private static TimeSpan GetTime(InputEventArgs e)
    {
        return TimeSpan.FromMilliseconds(e.Timestamp);
    }
}
