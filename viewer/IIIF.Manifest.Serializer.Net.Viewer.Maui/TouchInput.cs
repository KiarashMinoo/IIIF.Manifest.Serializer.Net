using IIIF.Manifests.Serializer.Viewer.Skia;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     Turns fingers, pens, and a pressed mouse button into panning, zooming, swipes, and taps. Positions are in the pixels
///     the content is drawn in.
/// </summary>
internal sealed class TouchInput(PanZoomController panZoom)
{
    // In device-independent units.
    private const double SwipeDistance = 48;
    private const double TapTolerance = 10;

    private static readonly TimeSpan SwipeDuration = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan TapDuration = TimeSpan.FromMilliseconds(300);

    private readonly Dictionary<long, (double X, double Y)> _pointers = [];

    private (double X, double Y) _start;
    private (double X, double Y) _position;
    private TimeSpan _startTime;
    private bool _isSimple; // one pointer that hasn't been joined by another
    private bool _isMouse;
    private bool _hasMoved;
    private bool _wasCoasting;
    private (bool Left, bool Right, bool Up, bool Down) _movable;

    /// <summary>Pixels per device-independent unit.</summary>
    public double Density { get; set; } = 1;

    /// <summary>Whether a pointer touches the view.</summary>
    public bool IsPressed => _pointers.Count > 0;

    /// <summary>Tells in which directions the content can be moved. Otherwise, a swipe isn't meant for the content.</summary>
    public Func<(bool Left, bool Right, bool Up, bool Down)> GetMovableDirections { get; init; } = () => default;

    /// <summary>Called with the direction in which a finger swiped, e.g. (-1, 0) to the left, if the content can't be moved there.</summary>
    public Action<int, int> Swiped { get; init; } = (_, _) => { };

    /// <summary>Called with the position of a tap with one finger or a click, and whether it was a click.</summary>
    public Action<double, double, bool> Tapped { get; init; } = (_, _, _) => { };

    /// <summary>A pointer has touched the view.</summary>
    /// <param name="id">Tells the pointers apart.</param>
    /// <param name="x">Horizontal position.</param>
    /// <param name="y">Vertical position.</param>
    /// <param name="time">Time of the event, on any clock.</param>
    /// <param name="isMouse">A mouse doesn't swipe.</param>
    public void Press(long id, double x, double y, TimeSpan time, bool isMouse = false)
    {
        _isSimple = _pointers.Count == 0;
        _isMouse = isMouse;
        _pointers[id] = (x, y);
        _position = GetCenter();
        if (_isSimple)
        {
            _start = _position;
            _startTime = time;
            _hasMoved = false;
            _wasCoasting = panZoom.Phase == PanZoomPhase.Coasting;
            _movable = GetMovableDirections();
        }

        panZoom.BeginInteraction(time);
    }

    /// <summary>A pointer has moved. Those that haven't touched the view before are ignored.</summary>
    public void Move(long id, double x, double y, TimeSpan time)
    {
        if (!_pointers.ContainsKey(id)) return;

        var oldSpread = GetSpread();
        _pointers[id] = (x, y);
        var center = GetCenter();
        var spread = GetSpread();

        if (Distance(center, _start) > TapTolerance * Density) _hasMoved = true;
        // Turning the page ends the gesture, but the finger is still there.
        if (panZoom.Phase != PanZoomPhase.Interacting) panZoom.BeginInteraction(time);
        panZoom.Drag(center.X - _position.X, center.Y - _position.Y, time);
        if (oldSpread > 0 && spread > 0) panZoom.ZoomAt(spread / oldSpread, center.X, center.Y);
        _position = center;
    }

    /// <summary>A pointer has left the view. After the last one, the content may coast on.</summary>
    public void Release(long id, double x, double y, TimeSpan time)
    {
        if (!_pointers.ContainsKey(id)) return;

        if (_pointers[id] != (x, y)) Move(id, x, y, time);
        _pointers.Remove(id);
        if (_pointers.Count > 0)
        {
            // The center jumps to the remaining fingers, which must not move the content.
            _position = GetCenter();
            panZoom.BeginInteraction(time);
            return;
        }

        if (_isSimple && !_hasMoved)
        {
            panZoom.Stop();
            // Touching content that coasts is for stopping it.
            if (time - _startTime <= TapDuration && !_wasCoasting) Tapped(x, y, _isMouse);
        }
        else if (_isSimple && !_isMouse && GetSwipe(time) is { } swipe)
        {
            panZoom.Stop();
            Swiped(swipe.X, swipe.Y);
        }
        else if (panZoom.Phase == PanZoomPhase.Interacting)
        {
            panZoom.EndInteraction(time);
        }
    }

    /// <summary>The system has taken over, e.g. for its own gesture. Android reports that for one of several pointers only.</summary>
    public void Cancel()
    {
        _pointers.Clear();
        if (panZoom.Phase == PanZoomPhase.Interacting) panZoom.Stop();
    }

    private (int X, int Y)? GetSwipe(TimeSpan time)
    {
        var (x, y) = (_position.X - _start.X, _position.Y - _start.Y);
        if (time - _startTime > SwipeDuration || Math.Max(Math.Abs(x), Math.Abs(y)) < SwipeDistance * Density) return null;

        if (Math.Abs(x) > 2 * Math.Abs(y)) return (x < 0 ? _movable.Left : _movable.Right) ? null : (Math.Sign(x), 0);
        if (Math.Abs(y) > 2 * Math.Abs(x)) return (y < 0 ? _movable.Up : _movable.Down) ? null : (0, Math.Sign(y));
        return null;
    }

    private (double X, double Y) GetCenter()
    {
        return (_pointers.Values.Average(p => p.X), _pointers.Values.Average(p => p.Y));
    }

    // Mean distance from the center; 0 for a single pointer.
    private double GetSpread()
    {
        if (_pointers.Count < 2) return 0;

        var center = GetCenter();
        return _pointers.Values.Average(p => Distance(p, center));
    }

    private static double Distance((double X, double Y) a, (double X, double Y) b)
    {
        return Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }
}
