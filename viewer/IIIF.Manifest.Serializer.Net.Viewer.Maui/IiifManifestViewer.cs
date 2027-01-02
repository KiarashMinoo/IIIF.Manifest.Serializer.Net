using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;
using Manifest = IIIF.Manifests.Serializer.Nodes.Manifest;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     Shows a IIIF manifest. The user zooms with two fingers or the mouse wheel, moves by dragging, and turns pages by
///     swiping or by tapping near the edge.
/// </summary>
/// <remarks>
///     Call <see cref="AppBuilderExtensions.UseIiifViewer" /> in <c>MauiProgram</c>. Memory is released while the control
///     isn't loaded, e.g. on a page that isn't shown.
/// </remarks>
public partial class IiifManifestViewer : ContentView
{
    private readonly PanZoomController _panZoom = new();
    private readonly HashSet<int> _requested = [];
    private readonly SortedDictionary<int, LoadedImages> _images = [];

    private readonly Command _nextCommand;
    private readonly Command _previousCommand;
    private readonly Command _zoomInCommand;
    private readonly Command _zoomOutCommand;
    private readonly Command _fitToViewCommand;

    private CanvasNavigator? _navigator;
    private CanvasView? _view;
    private IReadOnlyList<CanvasImage> _paintedImages = []; // of the view, to notice changes

    // Both are null while the control isn't loaded.
    private ImageRenderer? _renderer;
    private ViewerConnection? _activeConnection;

    // Changes when results that are still on their way are no longer wanted.
    private int _generation;
    private int _loading;

    // Where to go once the size is known.
    private ContentRegion? _pendingRegion;
    private bool _isSynchronizing;
    private bool _isFollowingScroll;
    private bool _isPainting;

    /// <summary>Creates a viewer without a manifest.</summary>
    public IiifManifestViewer()
    {
        _touch = new TouchInput(_panZoom) { GetMovableDirections = GetMovableDirections, Swiped = OnSwiped, Tapped = OnTapped };
        _nextCommand = new Command(() => GoToNext(), () => _navigator?.CanGoToNext == true);
        _previousCommand = new Command(() => GoToPrevious(), () => _navigator?.CanGoToPrevious == true);
        _zoomInCommand = new Command(() => ZoomBy(ZoomStep), () => _navigator is not null);
        _zoomOutCommand = new Command(() => ZoomBy(1 / ZoomStep), () => _navigator is not null);
        _fitToViewCommand = new Command(FitToView, () => _navigator?.CurrentCanvas is not null);

        // A right-to-left application would mirror the images otherwise.
        Surface = new SKCanvasView { EnableTouchEvents = true, FlowDirection = FlowDirection.LeftToRight };
        Surface.PaintSurface += OnPaintSurface;
        _overlayDrag = new OverlayDrag(() => ViewContent.CreateOverlayContext(_view, _panZoom.Viewport, GetDensity()), Surface.InvalidateSurface);
        Surface.Touch += OnTouch;
        MessageBar = new MessageBar();
        MessageBar.SignInRequested += OnSignInRequested;
        MessageBar.RetryRequested += (_, _) => Retry();
        Content = new Grid { Children = { Surface, MessageBar } };

        _panZoom.ViewportChanged += OnViewportChanged;
        Overlays.CollectionChanged += (_, _) => Surface.InvalidateSurface();
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
    }

    /// <summary>Raised when the user taps or clicks the content, e.g. to select what is there.</summary>
    public event EventHandler<ContentTappedEventArgs>? ContentTapped;

    /// <summary>Raised when another canvas is current or <see cref="Navigator" /> was replaced. Both are up to date then, while bound properties may not be.</summary>
    internal event EventHandler? PositionChanged;

    internal CanvasNavigator? Navigator => _navigator;

    /// <summary>The height of what floats above the lower edge, where messages must not be. Added to <see cref="MessageMargin" />.</summary>
    internal double FloatingSpace
    {
        get;
        set
        {
            field = value;
            UpdateMessageMargin();
        }
    }

    internal SKCanvasView Surface { get; }

    internal MessageBar MessageBar { get; }

    /// <summary>What part of the current canvases is on screen, in device pixels.</summary>
    internal Viewport Viewport => _panZoom.Viewport;

    /// <summary>Whether everything that is needed to draw the current view has arrived or failed.</summary>
    internal bool IsIdle => _loading == 0 && _renderer is { IsLoading: false };

    private bool IsContinuous => _navigator?.LayoutMode == CanvasLayoutMode.Continuous;

    /// <summary>Goes to the next page or pair of pages, or to the next canvas of a scroll.</summary>
    /// <returns>False if this is the end.</returns>
    public bool GoToNext()
    {
        return _navigator?.GoToNext() == true;
    }

    /// <summary>Goes to the previous page or pair of pages, or to the previous canvas of a scroll.</summary>
    /// <returns>False if this is the beginning.</returns>
    public bool GoToPrevious()
    {
        return _navigator?.GoToPrevious() == true;
    }

    /// <summary>
    ///     Goes to a canvas and zooms to a part of it, e.g. to the <see cref="TableOfContentsEntry.Target" /> of an entry
    ///     in the table of contents.
    /// </summary>
    /// <returns>False if the canvas isn't part of the manifest.</returns>
    public bool GoTo(CanvasTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (_navigator?.GoTo(target.CanvasId) != true) return false;

        if (target.Region is { Width: > 0, Height: > 0 } region) ShowRegion(_navigator.CurrentCanvas!.ToContent(region));
        else if (IsContinuous) ShowRegion(_navigator.CurrentCanvas!.Bounds);
        return true;
    }

    /// <summary>Zooms around the center of the view.</summary>
    /// <param name="factor">Above 1 zooms in.</param>
    public void ZoomBy(double factor)
    {
        _panZoom.ZoomAt(factor, _panZoom.Viewport.Width / 2, _panZoom.Viewport.Height / 2);
        FollowScroll();
    }

    /// <summary>Shows the current canvases as a whole; of a scroll, only the current one.</summary>
    public void FitToView()
    {
        if (IsContinuous) ShowRegion(_navigator!.CurrentCanvas!.Bounds);
        else _panZoom.FitToView();
    }

    /// <summary>
    ///     Loads images again that failed, and checks restricted ones again, e.g. because the user's session has ended
    ///     on the server.
    /// </summary>
    public void Retry()
    {
        // Raises AccessChanged, which leads to Reload.
        if (_activeConnection?.Authenticator is { } authenticator) authenticator.Refresh();
        else Reload();
    }

    /// <summary>
    ///     Shows what has changed inside the <see cref="Manifest" />, which the viewer doesn't notice by itself: canvases that
    ///     were added, removed, moved, or resized, and the images on them. The current canvas stays, and if its size did too,
    ///     also the zoom. Without such a change, it only draws the overlays again, so it can be called after every one.
    /// </summary>
    public void Refresh()
    {
        if (_navigator is not { } old) return;

        var navigator = new CanvasNavigator(Manifest!, layoutMode: LayoutMode);
        if (old.CurrentCanvas is { } current && navigator.Canvases.Count > 0)
        {
            var index = navigator.Canvases.ToList().FindIndex(x => ReferenceEquals(x, current.Canvas));
            navigator.GoTo(index >= 0 ? index : Math.Min(current.Index, navigator.Canvases.Count - 1));
        }

        var oldPlacements = _view?.Canvases ?? [];
        var placements = navigator.CurrentView?.Canvases ?? [];
        var hasSameLayout = old.LayoutMode == navigator.LayoutMode && ViewContent.HaveSameLayout(_view, navigator.CurrentView);

        _navigator = navigator;
        _navigator.CurrentChanged += OnCurrentChanged;
        SetValue(CanvasCountPropertyKey, navigator.Canvases.Count);
        if (!hasSameLayout)
        {
            SynchronizeCurrent();
            ShowView();
            return;
        }

        _view = navigator.CurrentView;
        SynchronizeCurrent();
        Surface.InvalidateSurface(); // overlays can show more than the images, e.g. annotations
        var paintedImages = ViewContent.GetPaintedImages(_view);
        var hasSameIndices = oldPlacements.Zip(placements).All(x => x.First.Index == x.Second.Index);
        if (hasSameIndices && paintedImages.SequenceEqual(_paintedImages)) return;

        _paintedImages = paintedImages;
        var images = oldPlacements.Zip(placements).Where(x => _images.ContainsKey(x.First.Index)).Select(x => (x.Second.Index, Images: _images[x.First.Index])).ToList();
        _images.Clear();
        foreach (var (index, loaded) in images) _images.Add(index, loaded);
        Reload();
    }

    private void UpdateMessageMargin()
    {
        MessageBar.Margin = new Thickness(MessageMargin.Left, MessageMargin.Top, MessageMargin.Right, MessageMargin.Bottom + FloatingSpace);
    }

    // ---- What to show

    private void OnManifestChanged(Manifest? oldManifest)
    {
        // Values that were bound before the manifest arrived say where to start. Those of another manifest mean nothing here.
        if (oldManifest is null) SetNavigator(CurrentCanvas?.Id, CurrentIndex);
        else SetNavigator(null, -1);
    }

    private void OnLayoutModeChanged()
    {
        if (_navigator is not null) SetNavigator(CurrentCanvas?.Id, CurrentIndex);
    }

    private void SetNavigator(string? canvasId, int index)
    {
        _navigator = Manifest is null ? null : new CanvasNavigator(Manifest, layoutMode: LayoutMode);
        if (_navigator is not null)
        {
            if ((canvasId is null || !_navigator.GoTo(canvasId)) && index >= 0 && index < _navigator.Canvases.Count) _navigator.GoTo(index);
            _navigator.CurrentChanged += OnCurrentChanged;
        }

        SetValue(CanvasCountPropertyKey, _navigator?.Canvases.Count ?? 0);
        SynchronizeCurrent();
        ShowView();
    }

    private void OnCurrentIndexChanged()
    {
        if (_isSynchronizing || _navigator is null) return;

        if (CurrentIndex >= 0 && CurrentIndex < _navigator.Canvases.Count) _navigator.GoTo(CurrentIndex);
        else SynchronizeCurrent();
    }

    private void OnCurrentCanvasChanged()
    {
        if (_isSynchronizing || _navigator is null) return;

        if (CurrentCanvas is null || !_navigator.GoTo(CurrentCanvas.Id)) SynchronizeCurrent();
    }

    private void OnCurrentChanged(object? sender, EventArgs e)
    {
        if (sender != _navigator) return;

        SynchronizeCurrent();
        if (_navigator!.CurrentView != _view) ShowView();
        else if (IsContinuous && !_isFollowingScroll) ShowRegion(_navigator.CurrentCanvas!.Bounds);
    }

    // MAUI delays setting a property from within its own change handler, so these values can arrive there after
    // _isSynchronizing was reset. They are those of the navigator, and going where it already is does nothing.
    private void SynchronizeCurrent()
    {
        _isSynchronizing = true;
        try
        {
            CurrentIndex = _navigator?.CurrentIndex ?? -1;
            CurrentCanvas = _navigator?.CurrentCanvas?.Canvas;
        }
        finally
        {
            _isSynchronizing = false;
        }

        _nextCommand.ChangeCanExecute();
        _previousCommand.ChangeCanExecute();
        _zoomInCommand.ChangeCanExecute();
        _zoomOutCommand.ChangeCanExecute();
        _fitToViewCommand.ChangeCanExecute();
        PositionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ShowView()
    {
        _overlayDrag.Cancel();
        _view = _navigator?.CurrentView;
        _paintedImages = ViewContent.GetPaintedImages(_view);
        _pendingRegion = null;
        _images.Clear();
        MessageBar.SignInError = string.Empty;
        if (_view is not null)
        {
            _panZoom.SetContentSize(_view.Width, _view.Height);
            if (IsContinuous) ShowRegion(_navigator!.CurrentCanvas!.Bounds);
        }

        UpdateImages();
        Reload();
    }

    private void ShowRegion(ContentRegion region)
    {
        if (_panZoom.Viewport.IsEmpty) _pendingRegion = region;
        else _panZoom.ShowRegion(region);
    }

    /// <summary>After the user has moved a scroll, makes sure that the current canvas is one of those on screen.</summary>
    private void FollowScroll()
    {
        if (!IsContinuous || _panZoom.Viewport.IsEmpty) return;

        var region = _panZoom.Viewport.VisibleRegion;
        var visible = _view!.FindCanvases(region);
        if (visible.Count == 0 || visible.Any(x => x.Index == _navigator!.CurrentIndex)) return;

        _isFollowingScroll = true;
        try
        {
            _navigator!.GoTo(visible.MinBy(x => GetDistance(x.Bounds, region))!.Index);
        }
        finally
        {
            _isFollowingScroll = false;
        }

        static double GetDistance(ContentRegion a, ContentRegion b)
        {
            return Math.Abs(a.X + a.Width / 2 - b.X - b.Width / 2) + Math.Abs(a.Y + a.Height / 2 - b.Y - b.Height / 2);
        }
    }

    // ---- Loading

    private void OnConnectionChanged()
    {
        if (_renderer is null) return;

        Detach();
        _images.Clear();
        Attach();
    }

    internal void Attach()
    {
        if (_renderer is not null) return; // Loaded can be raised twice in a row

        _activeConnection = Connection ?? ViewerConnection.Default;
        if (_activeConnection.Authenticator is { } authenticator) authenticator.AccessChanged += OnAccessChanged;
        _renderer = new ImageRenderer(new LocalImageProvider(LocalImages, _activeConnection.DataProvider));
        _renderer.RepaintNeeded += OnRepaintNeeded;
        _renderer.LoadFailed += OnTileLoadFailed;
        UpdateImages();
        Reload();
    }

    internal void Detach()
    {
        if (_renderer is null) return;

        StopCoastingTimer();
        _overlayDrag.Release();
        _touch.Cancel();
        _panZoom.Stop();
        _generation++;
        if (_activeConnection?.Authenticator is { } authenticator) authenticator.AccessChanged -= OnAccessChanged;
        _renderer.RepaintNeeded -= OnRepaintNeeded;
        _renderer.LoadFailed -= OnTileLoadFailed;
        _renderer.Dispose();
        _renderer = null;
        _activeConnection = null;
    }

    /// <summary>Loads the canvases of the view again. What is on screen stays there until the new images have arrived.</summary>
    private void Reload()
    {
        _generation++;
        _loading = 0;
        _requested.Clear();
        SetValue(LoadErrorPropertyKey, null);
        RequestCanvases();
    }

    private void RequestCanvases()
    {
        if (_renderer is null || _view is null) return;

        // A scroll can have hundreds of canvases, so only those on screen are loaded.
        var wanted = IsContinuous ? _view.FindCanvases(_panZoom.Viewport.VisibleRegion) : _view.Canvases;
        foreach (var placement in wanted)
            if (_requested.Add(placement.Index))
                _ = LoadAsync(placement);
    }

    /// <summary>Loads one canvas. Each is loaded on its own, so that a failure doesn't affect the facing page.</summary>
    private async Task LoadAsync(CanvasPlacement placement)
    {
        var generation = _generation;
        var loader = _activeConnection!.ImageLoader;
        _loading++;

        LoadedImages? images = null;
        Exception? error = null;
        try
        {
            images = await loader.LoadAsync([placement]);
        }
        catch (Exception exception)
        {
            error = exception; // reported below, since nobody awaits this task
        }

        if (generation != _generation) return;

        _loading--;
        if (images is not null) _images[placement.Index] = images;
        else _images.Remove(placement.Index);
        UpdateImages();
        if (error is not null) SetValue(LoadErrorPropertyKey, error);
        if (_loading == 0) loader.Preload(_navigator!.GetAdjacentCanvases());
    }

    private void UpdateImages()
    {
        _renderer?.SetImages(_images.Values.SelectMany(x => x.Images));
        SetValue(RestrictedImagesPropertyKey, _images.Values.SelectMany(x => x.Restricted).ToArray());
        Surface.InvalidateSurface();
    }

    // The renderer and the authenticator raise their events on background threads.
    private void OnAccessChanged(object? sender, EventArgs e)
    {
        Dispatcher.Dispatch(() =>
        {
            if (sender == _activeConnection?.Authenticator) Reload();
        });
    }

    private void OnTileLoadFailed(object? sender, ImageLoadFailedEventArgs e)
    {
        Dispatcher.Dispatch(() =>
        {
            if (sender == _renderer) SetValue(LoadErrorPropertyKey, e.Exception);
        });
    }

    private void OnRepaintNeeded(object? sender, EventArgs e)
    {
        Dispatcher.Dispatch(Surface.InvalidateSurface);
    }

    // ---- Drawing

    private void OnViewportChanged(object? sender, EventArgs e)
    {
        if (!_isPainting) Surface.InvalidateSurface();
        // Results that are at hand would change the layout, which isn't allowed while painting.
        if (IsContinuous) Dispatcher.Dispatch(RequestCanvases);
    }

    private void OnPaintSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        Paint(e.Surface.Canvas, e.Info.Width, e.Info.Height);
    }

    internal void Paint(SKCanvas canvas, int width, int height)
    {
        _isPainting = true;
        try
        {
            _panZoom.SetViewSize(width, height);
            if (_pendingRegion is { } region && !_panZoom.Viewport.IsEmpty)
            {
                _pendingRegion = null;
                _panZoom.ShowRegion(region);
            }

            canvas.Clear(SKColors.Transparent); // leaves the background to MAUI
            _renderer?.Render(canvas, _panZoom.Viewport);
            PaintAbove(canvas);
        }
        finally
        {
            _isPainting = false;
        }
    }

    /// <summary>Returns the number of pixels per device-independent unit.</summary>
    private double GetDensity()
    {
        return Surface.Width > 0 && Surface.CanvasSize.Width > 0 ? Surface.CanvasSize.Width / Surface.Width : 1;
    }

    private void PaintAbove(SKCanvas canvas)
    {
        var density = GetDensity();
        ViewContent.PaintHighlights(canvas, _view, _panZoom.Viewport, Highlights, HighlightColor.ToSKColor(), density);
        ViewContent.PaintOverlays(canvas, _view, _panZoom.Viewport, Overlays, density);
    }

    // ---- Messages

    private void UpdateMessages()
    {
        // The initial values of the properties are set before the constructor runs.
        MessageBar?.Update(RestrictedImages, LoadError, Texts, ShowMessages);
    }

    private async void OnSignInRequested(object? sender, PromptItem item)
    {
        if (_activeConnection?.Authenticator is not { } authenticator) return;

        MessageBar.CanSignIn = false;
        MessageBar.SignInError = string.Empty;
        try
        {
            var result = await authenticator.SignInAsync(item.Prompt);
            if (result.IsSignedIn) return;

            var message = MessageBar.Join(LabelText.Get(result.Heading), LabelText.Get(result.Note));
            MessageBar.SignInError = message.Length > 0 ? message : Texts.SignInFailed;
        }
        catch (Exception exception)
        {
            // E.g. there is no browser. Nobody else would see the error.
            MessageBar.SignInError = $"{Texts.SignInFailed} {exception.Message}";
        }
        finally
        {
            MessageBar.CanSignIn = true;
        }
    }
}
