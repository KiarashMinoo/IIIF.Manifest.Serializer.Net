using System.Diagnostics;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp.Views.Maui;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

public partial class IiifManifestViewer
{
    private const double ZoomStep = 1.25;
    private const double WheelStep = 120;

    // Part of the width at each side, or of the height, where a tap turns the page.
    private const double TapZone = 0.2;

    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(1000d / 60);

    private readonly TouchInput _touch;
    private readonly OverlayDrag _overlayDrag;
    private IDispatcherTimer? _coastingTimer;
    private long _lastFrame;

    // Where the pointer is that an overlay follows.
    private (long Id, double X, double Y) _overlayPointer;

    /// <summary>Handles one event of the surface.</summary>
    /// <param name="e">The event, with its position in pixels.</param>
    /// <param name="time">When it happened. The event itself doesn't tell.</param>
    internal void HandleTouch(SKTouchEventArgs e, TimeSpan time)
    {
        var (x, y) = (e.Location.X, e.Location.Y);
        _touch.Density = GetDensity();
        switch (e.ActionType)
        {
            case SKTouchAction.Pressed when e.DeviceType != SKTouchDeviceType.Mouse || e.MouseButton == SKMouseButton.Left:
                StopCoastingTimer();
                Press(e, time);
                break;
            case SKTouchAction.Moved when e.InContact && _overlayDrag.IsHeld:
                _overlayPointer = (e.Id, x, y);
                _overlayDrag.Move(x, y);
                break;
            case SKTouchAction.Moved when e.InContact:
                _touch.Move(e.Id, x, y, time);
                FollowScroll();
                break;
            case SKTouchAction.Released when _overlayDrag.IsHeld:
                _overlayDrag.End(x, y);
                break;
            case SKTouchAction.Released:
                _touch.Release(e.Id, x, y, time);
                FollowScroll();
                if (_panZoom.Phase == PanZoomPhase.Coasting) StartCoastingTimer();
                break;
            case SKTouchAction.Cancelled:
                _overlayDrag.Release();
                _touch.Cancel();
                break;
            case SKTouchAction.WheelChanged:
                _panZoom.ZoomAt(Math.Pow(ZoomStep, e.WheelDelta / WheelStep), x, y);
                FollowScroll();
                break;
            default:
                return;
        }

        // Without this, the platforms don't report the rest of the gesture.
        e.Handled = true;
    }

    private void Press(SKTouchEventArgs e, TimeSpan time)
    {
        var (x, y) = (e.Location.X, e.Location.Y);
        if (_overlayDrag.IsHeld)
        {
            // Two fingers are for zooming, also while the first one was drawing.
            _overlayDrag.Release();
            _touch.Press(_overlayPointer.Id, _overlayPointer.X, _overlayPointer.Y, time);
        }
        else if (!_touch.IsPressed && _overlayDrag.Begin(Overlays, x, y))
        {
            _overlayPointer = (e.Id, x, y);
            _panZoom.Stop();
            return;
        }

        _touch.Press(e.Id, x, y, time, e.DeviceType == SKTouchDeviceType.Mouse);
    }

    private void OnTouch(object? sender, SKTouchEventArgs e)
    {
        HandleTouch(e, Stopwatch.GetElapsedTime(0));
    }

    private (bool Left, bool Right, bool Up, bool Down) GetMovableDirections()
    {
        if (_view is null || _panZoom.Viewport.IsEmpty) return default;

        var region = _panZoom.Viewport.VisibleRegion;
        var tolerance = 1 / _panZoom.Viewport.Scale; // one pixel
        return (region.X + region.Width < _view.Width - tolerance, region.X > tolerance, region.Y + region.Height < _view.Height - tolerance, region.Y > tolerance);
    }

    private void OnSwiped(int x, int y)
    {
        // A scroll isn't divided into pages. At its end there is nothing more to see.
        if (!IsContinuous) TurnPage(-x, -y);
    }

    private void OnTapped(double x, double y, bool isMouse)
    {
        if (_view is not null && !_panZoom.Viewport.IsEmpty)
        {
            var e = new ContentTappedEventArgs(_view, _panZoom.Viewport.ToContent(x, y), _panZoom.Viewport.Scale / _touch.Density);
            ContentTapped?.Invoke(this, e);
            if (e.Handled) return;
        }

        if (isMouse) return;

        // Who has zoomed in looks at details, and would lose the place.
        if (_panZoom.Viewport.IsEmpty || (!IsContinuous && _panZoom.Viewport.Scale > _panZoom.FitScale * 1.01)) return;

        TurnPage(GetSide(x / _panZoom.Viewport.Width), GetSide(y / _panZoom.Viewport.Height));

        static int GetSide(double position)
        {
            return position < TapZone ? -1 : position > 1 - TapZone ? 1 : 0;
        }
    }

    /// <summary>Turns to the page that lies in a direction, e.g. (1, 0) for the one to the right.</summary>
    private void TurnPage(int x, int y)
    {
        var direction = _navigator?.ViewingDirection.Value;
        var step = direction == ViewingDirection.Rtl.Value ? -x
            : direction == ViewingDirection.Ttb.Value ? y
            : direction == ViewingDirection.Btt.Value ? -y
            : x;
        if (step > 0) GoToNext();
        else if (step < 0) GoToPrevious();
    }

    private void StartCoastingTimer()
    {
        if (_renderer is null) return;

        if (_coastingTimer is null)
        {
            _coastingTimer = Dispatcher.CreateTimer();
            _coastingTimer.Interval = FrameInterval;
            _coastingTimer.Tick += OnFrame;
        }

        _lastFrame = Stopwatch.GetTimestamp();
        _coastingTimer.Start();
    }

    private void StopCoastingTimer()
    {
        _coastingTimer?.Stop();
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp();
        var isMoving = _panZoom.Advance(Stopwatch.GetElapsedTime(_lastFrame, now));
        _lastFrame = now;
        if (!isMoving) StopCoastingTimer();
        FollowScroll();
    }
}
