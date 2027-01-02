using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp;
using SkiaSharp.Views.Desktop;

namespace IIIF.Manifests.Serializer.Viewer.Wpf;

/// <summary>
///     Shows a IIIF manifest. The user zooms with the mouse wheel or the plus and minus keys, moves by dragging or with
///     the arrow keys, and turns pages with Page Up and Page Down.
/// </summary>
/// <remarks>
///     Handles the commands <see cref="NavigationCommands.NextPage" />, <see cref="NavigationCommands.PreviousPage" />,
///     <see cref="NavigationCommands.IncreaseZoom" />, <see cref="NavigationCommands.DecreaseZoom" />, and
///     <see cref="FitToViewCommand" />, so buttons only need this control as their command target. <see cref="ViewerToolbar" /> has such buttons.
///     Memory is released while the control isn't loaded, e.g. on a hidden tab.
/// </remarks>
public partial class IiifManifestViewer : UserControl
{
    /// <summary>Calls <see cref="FitToView" /> of the viewer that is the command target.</summary>
    public static readonly RoutedUICommand FitToViewCommand = new("Fit whole page", "FitToView", typeof(IiifManifestViewer));

    private readonly PanZoomController _panZoom = new();
    private readonly HashSet<int> _requested = [];
    private readonly SortedDictionary<int, LoadedImages> _images = [];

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
        InitializeComponent();
        _overlayDrag = new OverlayDrag(() => ViewContent.CreateOverlayContext(_view, _panZoom.Viewport, VisualTreeHelper.GetDpi(Surface).DpiScaleX), Surface.InvalidateVisual);
        _panZoom.ViewportChanged += OnViewportChanged;
        Overlays.CollectionChanged += (_, _) => Surface.InvalidateVisual();
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();

        AddCommand(NavigationCommands.NextPage, () => GoToNext(), () => _navigator?.CanGoToNext == true);
        AddCommand(NavigationCommands.PreviousPage, () => GoToPrevious(), () => _navigator?.CanGoToPrevious == true);
        AddCommand(NavigationCommands.IncreaseZoom, () => ZoomBy(ZoomStep), () => _navigator is not null);
        AddCommand(NavigationCommands.DecreaseZoom, () => ZoomBy(1 / ZoomStep), () => _navigator is not null);
        AddCommand(FitToViewCommand, FitToView, () => _navigator?.CurrentCanvas is not null);
    }

    /// <summary>
    ///     Raised when the user clicks without dragging, also beside the canvases. A click that stops content that still
    ///     glides doesn't count.
    /// </summary>
    public event EventHandler<ContentClickedEventArgs>? ContentClicked;

    /// <summary>Raised when another canvas is current or <see cref="Navigator" /> was replaced. Both are up to date then, while bound properties may not be.</summary>
    internal event EventHandler? PositionChanged;

    internal CanvasNavigator? Navigator => _navigator;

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
        Surface.InvalidateVisual(); // overlays can show more than the images, e.g. annotations
        var paintedImages = ViewContent.GetPaintedImages(_view);
        var hasSameIndices = oldPlacements.Zip(placements).All(x => x.First.Index == x.Second.Index);
        if (hasSameIndices && paintedImages.SequenceEqual(_paintedImages)) return;

        _paintedImages = paintedImages;
        var images = oldPlacements.Zip(placements).Where(x => _images.ContainsKey(x.First.Index)).Select(x => (x.Second.Index, Images: _images[x.First.Index])).ToList();
        _images.Clear();
        foreach (var (index, loaded) in images) _images.Add(index, loaded);
        Reload();
    }

    private void AddCommand(ICommand command, Action execute, Func<bool> canExecute)
    {
        CommandBindings.Add(new CommandBinding(command, (_, _) => execute(), (_, e) => e.CanExecute = canExecute()));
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

    private void SynchronizeCurrent()
    {
        _isSynchronizing = true;
        try
        {
            SetCurrentValue(CurrentIndexProperty, _navigator?.CurrentIndex ?? -1);
            SetCurrentValue(CurrentCanvasProperty, _navigator?.CurrentCanvas?.Canvas);
        }
        finally
        {
            _isSynchronizing = false;
        }

        CommandManager.InvalidateRequerySuggested();
        PositionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ShowView()
    {
        _overlayDrag.Cancel();
        _view = _navigator?.CurrentView;
        _paintedImages = ViewContent.GetPaintedImages(_view);
        _pendingRegion = null;
        _images.Clear();
        SignInError.Text = string.Empty;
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

    private void Attach()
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

    private void Detach()
    {
        if (_renderer is null) return;

        StopCoasting();
        _overlayDrag.Cancel();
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
    }

    // The renderer and the authenticator raise their events on background threads.
    private void OnAccessChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (sender == _activeConnection?.Authenticator) Reload();
        });
    }

    private void OnTileLoadFailed(object? sender, ImageLoadFailedEventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (sender == _renderer) SetValue(LoadErrorPropertyKey, e.Exception);
        });
    }

    private void OnRepaintNeeded(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Render, Surface.InvalidateVisual);
    }

    // ---- Drawing

    private void OnViewportChanged(object? sender, EventArgs e)
    {
        if (!_isPainting) Surface.InvalidateVisual();
        // Results that are at hand would change the layout, which isn't allowed while painting.
        if (IsContinuous) Dispatcher.BeginInvoke(RequestCanvases);
    }

    private void OnPaintSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        _isPainting = true;
        try
        {
            _panZoom.SetViewSize(e.Info.Width, e.Info.Height);
            if (_pendingRegion is { } region && !_panZoom.Viewport.IsEmpty)
            {
                _pendingRegion = null;
                _panZoom.ShowRegion(region);
            }

            e.Surface.Canvas.Clear(SKColors.Transparent); // leaves the background to WPF
            _renderer?.Render(e.Surface.Canvas, _panZoom.Viewport);
            var color = HighlightColor;
            var density = VisualTreeHelper.GetDpi(Surface).DpiScaleX;
            ViewContent.PaintHighlights(e.Surface.Canvas, _view, _panZoom.Viewport, Highlights, new SKColor(color.R, color.G, color.B, color.A), density);
            ViewContent.PaintOverlays(e.Surface.Canvas, _view, _panZoom.Viewport, Overlays, density);
        }
        finally
        {
            _isPainting = false;
        }
    }

    // ---- Messages

    private void UpdateMessages()
    {
        var prompts = PromptItem.Create(RestrictedImages, Texts.SignIn);
        Prompts.ItemsSource = prompts;
        AccessMessage.Text = string.Join(Environment.NewLine, RestrictedImages
            .Select(x => string.Join(Environment.NewLine, new[] { LabelText.Get(x.Access.Heading), LabelText.Get(x.Access.Note) }.Where(text => text.Length > 0)))
            .Select(x => x.Length == 0 && prompts.Count == 0 ? Texts.Restricted : x)
            .Where(x => x.Length > 0)
            .Distinct());

        LoadErrorPanel.Visibility = LoadError is null ? Visibility.Collapsed : Visibility.Visible;
        LoadErrorMessage.Text = Texts.LoadFailed;
        LoadErrorMessage.ToolTip = LoadError?.Message;
        RetryButton.Content = Texts.Retry;
        MessageBar.Visibility = ShowMessages && (RestrictedImages.Count > 0 || LoadError is not null) ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnSignInClick(object sender, RoutedEventArgs e)
    {
        if (_activeConnection?.Authenticator is not { } authenticator || ((FrameworkElement)sender).DataContext is not PromptItem item) return;

        Prompts.IsEnabled = false;
        SignInError.Text = string.Empty;
        try
        {
            var result = await authenticator.SignInAsync(item.Prompt);
            if (result.IsSignedIn) return;

            var message = string.Join(Environment.NewLine, new[] { LabelText.Get(result.Heading), LabelText.Get(result.Note) }.Where(x => x.Length > 0));
            SignInError.Text = message.Length > 0 ? message : Texts.SignInFailed;
        }
        catch (Exception exception)
        {
            // E.g. the WebView2 runtime is missing. Nobody else would see the error.
            SignInError.Text = $"{Texts.SignInFailed} {exception.Message}";
        }
        finally
        {
            Prompts.IsEnabled = true;
        }
    }

    private void OnRetryClick(object sender, RoutedEventArgs e)
    {
        Retry();
    }
}
