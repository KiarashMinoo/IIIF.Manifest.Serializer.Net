namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     The pan and zoom state of a view. The host translates mouse, touch, or keyboard input into calls to
///     this class and calls <see cref="Advance" /> on every frame while <see cref="Phase" /> is
///     <see cref="PanZoomPhase.Coasting" />. Not thread-safe: use it from the UI thread.
/// </summary>
/// <remarks>
///     Positions and distances are in screen pixels, relative to the top left of the view. They have to be
///     the pixels the content is rendered in, so on a high-density display a host that receives
///     device-independent units has to convert them.
/// </remarks>
public sealed class PanZoomController
{
    // How far back to look when measuring the speed at which a gesture was released.
    private static readonly TimeSpan VelocityWindow = TimeSpan.FromMilliseconds(100);

    private const double ScaleTolerance = 1e-9;

    private readonly PanZoomOptions _options;
    private readonly List<PanSample> _samples = [];

    private double _contentWidth;
    private double _contentHeight;
    private double _velocityX;
    private double _velocityY;
    private Viewport _viewport;

    /// <summary>Creates a controller. It has nothing to show until both sizes are set.</summary>
    public PanZoomController(PanZoomOptions? options = null)
    {
        _options = options ?? new PanZoomOptions();
        if (!IsPositive(_options.MinScaleRelativeToFit)) throw new ArgumentOutOfRangeException(nameof(options), "MinScaleRelativeToFit must be positive.");
        if (!IsPositive(_options.MaxScale)) throw new ArgumentOutOfRangeException(nameof(options), "MaxScale must be positive.");
        if (!IsPositive(_options.Friction)) throw new ArgumentOutOfRangeException(nameof(options), "Friction must be positive.");
        if (double.IsNaN(_options.MinCoastingSpeed) || _options.MinCoastingSpeed <= 0) throw new ArgumentOutOfRangeException(nameof(options), "MinCoastingSpeed must be positive.");
    }

    /// <summary>Raised when <see cref="Viewport" /> has changed and the view needs to be redrawn.</summary>
    public event EventHandler? ViewportChanged;

    /// <summary>The visible part of the content; empty until both sizes are set.</summary>
    public Viewport Viewport
    {
        get => _viewport;
        private set
        {
            if (_viewport == value) return;

            _viewport = value;
            ViewportChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>What the controller is doing.</summary>
    public PanZoomPhase Phase { get; private set; }

    /// <summary>The scale at which the whole content just fits the view; 0 until both sizes are set.</summary>
    public double FitScale => HasContent && _viewport is { Width: > 0, Height: > 0 }
        ? Math.Min(_viewport.Width / _contentWidth, _viewport.Height / _contentHeight)
        : 0;

    /// <summary>Smallest scale the user can zoom out to.</summary>
    public double MinScale => Math.Min(FitScale * _options.MinScaleRelativeToFit, MaxScale);

    /// <summary>Largest scale the user can zoom in to.</summary>
    public double MaxScale => Math.Max(_options.MaxScale, FitScale);

    private bool HasContent => _contentWidth > 0;

    /// <summary>
    ///     Sets the size of the content, e.g. the canvas width and height, and fits it to the view.
    /// </summary>
    public void SetContentSize(double width, double height)
    {
        if (!IsPositive(width)) throw new ArgumentOutOfRangeException(nameof(width));
        if (!IsPositive(height)) throw new ArgumentOutOfRangeException(nameof(height));

        _contentWidth = width;
        _contentHeight = height;
        FitToView();
    }

    /// <summary>
    ///     Sets the size of the view. The content at the center stays there, and content that was fitted to
    ///     the view is fitted again. A size of 0 is allowed, since hosts report it before layout.
    /// </summary>
    public void SetViewSize(double width, double height)
    {
        EnsureFinite(width, nameof(width));
        EnsureFinite(height, nameof(height));
        if (width < 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height < 0) throw new ArgumentOutOfRangeException(nameof(height));

        var old = _viewport;
        var wasFitted = old.IsEmpty || Math.Abs(old.Scale - FitScale) <= FitScale * ScaleTolerance;
        // The limits below are computed from the new size, but the event is raised only once, by the final change.
        _viewport = old with { Width = width, Height = height };
        var next = _viewport;
        if (HasContent && width > 0 && height > 0)
        {
            var scale = wasFitted ? FitScale : ClampScale(old.Scale);
            var centerX = old.IsEmpty ? _contentWidth / 2 : old.X + old.Width / old.Scale / 2;
            var centerY = old.IsEmpty ? _contentHeight / 2 : old.Y + old.Height / old.Scale / 2;
            next = Clamp(new Viewport(centerX - width / scale / 2, centerY - height / scale / 2, scale, width, height));
        }

        _viewport = old;
        Viewport = next;
    }

    /// <summary>Shows the whole content, centered. Ends any gesture or inertia.</summary>
    public void FitToView()
    {
        Stop();
        var scale = FitScale;
        if (scale > 0) Viewport = Clamp(_viewport with { Scale = scale });
    }

    /// <summary>
    ///     Shows a part of the content as large as the zoom limits allow, centered as far as the content's edges
    ///     allow. Ends any gesture or inertia. Does nothing until both sizes are set.
    /// </summary>
    /// <param name="region">E.g. one canvas of a scroll, or the section a table of contents entry leads to.</param>
    public void ShowRegion(ContentRegion region)
    {
        EnsureFinite(region.X, nameof(region));
        EnsureFinite(region.Y, nameof(region));
        if (!IsPositive(region.Width) || !IsPositive(region.Height)) throw new ArgumentOutOfRangeException(nameof(region), "Width and height must be positive.");

        Stop();
        if (!(FitScale > 0)) return;

        var scale = ClampScale(Math.Min(_viewport.Width / region.Width, _viewport.Height / region.Height));
        Viewport = Clamp(_viewport with
        {
            X = region.X + region.Width / 2 - _viewport.Width / scale / 2,
            Y = region.Y + region.Height / 2 - _viewport.Height / scale / 2,
            Scale = scale
        });
    }

    /// <summary>
    ///     Starts following a gesture and stops any inertia. A host that has no use for inertia, such as one
    ///     handling only the mouse wheel and the keyboard, can call <see cref="Pan" /> and
    ///     <see cref="ZoomAt" /> without this.
    /// </summary>
    /// <param name="timestamp">
    ///     Time of the input event, on any clock that is also used for the rest of the gesture.
    /// </param>
    public void BeginInteraction(TimeSpan timestamp)
    {
        Stop();
        Phase = PanZoomPhase.Interacting;
        _samples.Add(new PanSample(timestamp, 0, 0));
    }

    /// <summary>
    ///     Moves the content along with the pointer during a gesture, and records the movement for inertia.
    /// </summary>
    /// <param name="deltaX">Distance since the previous call; positive moves the content to the right.</param>
    /// <param name="deltaY">Distance since the previous call; positive moves the content down.</param>
    /// <param name="timestamp">Time of the input event.</param>
    /// <exception cref="InvalidOperationException">No gesture is in progress.</exception>
    public void Drag(double deltaX, double deltaY, TimeSpan timestamp)
    {
        EnsureFinite(deltaX, nameof(deltaX));
        EnsureFinite(deltaY, nameof(deltaY));
        EnsureInteracting();

        var last = _samples[^1];
        // Of the samples older than the window only the newest is needed, as the starting point.
        while (_samples.Count > 1 && timestamp - _samples[1].Timestamp >= VelocityWindow) _samples.RemoveAt(0);
        _samples.Add(new PanSample(timestamp, last.X + deltaX, last.Y + deltaY));
        Move(deltaX, deltaY);
    }

    /// <summary>
    ///     Ends a gesture. If the content was still moving, it coasts on: call <see cref="Advance" /> on every
    ///     frame until that returns false.
    /// </summary>
    /// <param name="timestamp">Time of the input event.</param>
    /// <exception cref="InvalidOperationException">No gesture is in progress.</exception>
    public void EndInteraction(TimeSpan timestamp)
    {
        EnsureInteracting();

        var last = _samples[^1];
        var first = _samples.FindLast(x => timestamp - x.Timestamp >= VelocityWindow) ?? _samples[0];
        var seconds = (timestamp - first.Timestamp).TotalSeconds;
        Stop();
        if (seconds <= 0) return;

        _velocityX = (last.X - first.X) / seconds;
        _velocityY = (last.Y - first.Y) / seconds;
        if (IsFastEnoughToCoast()) Phase = PanZoomPhase.Coasting;
    }

    /// <summary>Moves the content by a fixed distance, e.g. for an arrow key. Stops any inertia.</summary>
    /// <param name="deltaX">Positive moves the content to the right.</param>
    /// <param name="deltaY">Positive moves the content down.</param>
    public void Pan(double deltaX, double deltaY)
    {
        EnsureFinite(deltaX, nameof(deltaX));
        EnsureFinite(deltaY, nameof(deltaY));

        StopCoasting();
        Move(deltaX, deltaY);
    }

    /// <summary>
    ///     Zooms while keeping the content under the given position in place, as far as the bounds allow.
    ///     Can be used during a gesture, e.g. a pinch. Stops any inertia.
    /// </summary>
    /// <param name="factor">Factor to multiply the scale by; above 1 zooms in.</param>
    /// <param name="screenX">X position of the pointer or the center of the pinch.</param>
    /// <param name="screenY">Y position of the pointer or the center of the pinch.</param>
    public void ZoomAt(double factor, double screenX, double screenY)
    {
        if (!IsPositive(factor)) throw new ArgumentOutOfRangeException(nameof(factor));
        EnsureFinite(screenX, nameof(screenX));
        EnsureFinite(screenY, nameof(screenY));

        StopCoasting();
        if (_viewport.IsEmpty) return;

        var scale = ClampScale(_viewport.Scale * factor);
        var anchor = _viewport.ToContent(screenX, screenY);
        Viewport = Clamp(_viewport with { X = anchor.X - screenX / scale, Y = anchor.Y - screenY / scale, Scale = scale });
    }

    /// <summary>Zooms to a scale around the center of the view, e.g. for a slider or a 1:1 button.</summary>
    /// <param name="scale">Screen pixels per content unit; limited to <see cref="MinScale" /> and <see cref="MaxScale" />.</param>
    public void ZoomTo(double scale)
    {
        if (!IsPositive(scale)) throw new ArgumentOutOfRangeException(nameof(scale));
        if (_viewport.IsEmpty) return;

        ZoomAt(ClampScale(scale) / _viewport.Scale, _viewport.Width / 2, _viewport.Height / 2);
    }

    /// <summary>
    ///     Moves the inertia on. The path doesn't depend on the frame rate.
    /// </summary>
    /// <param name="elapsed">Time since the previous call, or since the gesture ended.</param>
    /// <returns>Whether the content is still moving and another frame is needed.</returns>
    public bool Advance(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(elapsed));
        if (Phase != PanZoomPhase.Coasting) return false;

        // Exponential decay: v(t) = v0 * e^(-kt), whose integral is the distance.
        var decay = Math.Exp(-_options.Friction * elapsed.TotalSeconds);
        var deltaX = _velocityX * (1 - decay) / _options.Friction;
        var deltaY = _velocityY * (1 - decay) / _options.Friction;
        var (reachedEdgeX, reachedEdgeY) = Move(deltaX, deltaY);
        _velocityX = reachedEdgeX ? 0 : _velocityX * decay;
        _velocityY = reachedEdgeY ? 0 : _velocityY * decay;

        if (!IsFastEnoughToCoast()) StopCoasting();
        return Phase == PanZoomPhase.Coasting;
    }

    /// <summary>Ends any gesture or inertia and leaves the content where it is.</summary>
    public void Stop()
    {
        Phase = PanZoomPhase.Idle;
        _samples.Clear();
        _velocityX = _velocityY = 0;
    }

    private void StopCoasting()
    {
        if (Phase == PanZoomPhase.Coasting) Stop();
    }

    private (bool ReachedEdgeX, bool ReachedEdgeY) Move(double deltaX, double deltaY)
    {
        if (_viewport.IsEmpty) return (true, true);

        var target = _viewport with { X = _viewport.X - deltaX / _viewport.Scale, Y = _viewport.Y - deltaY / _viewport.Scale };
        var allowed = Clamp(target);
        Viewport = allowed;
        return (!allowed.X.Equals(target.X), !allowed.Y.Equals(target.Y));
    }

    private Viewport Clamp(Viewport viewport)
    {
        return viewport with
        {
            X = ClampPosition(viewport.X, viewport.Width / viewport.Scale, _contentWidth),
            Y = ClampPosition(viewport.Y, viewport.Height / viewport.Scale, _contentHeight)
        };
    }

    private static double ClampPosition(double position, double visibleLength, double contentLength)
    {
        var overflow = contentLength - visibleLength;
        return overflow <= 0 ? overflow / 2 : Math.Clamp(position, 0, overflow);
    }

    private double ClampScale(double scale)
    {
        return Math.Clamp(scale, MinScale, MaxScale);
    }

    private bool IsFastEnoughToCoast()
    {
        return Math.Sqrt(_velocityX * _velocityX + _velocityY * _velocityY) >= _options.MinCoastingSpeed;
    }

    private void EnsureInteracting()
    {
        if (Phase != PanZoomPhase.Interacting) throw new InvalidOperationException($"Call {nameof(BeginInteraction)} first.");
    }

    private static bool IsPositive(double value)
    {
        return value > 0 && !double.IsInfinity(value);
    }

    private static void EnsureFinite(double value, string parameterName)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(parameterName);
    }

    // Pointer position relative to the start of the gesture.
    private sealed record PanSample(TimeSpan Timestamp, double X, double Y);
}
