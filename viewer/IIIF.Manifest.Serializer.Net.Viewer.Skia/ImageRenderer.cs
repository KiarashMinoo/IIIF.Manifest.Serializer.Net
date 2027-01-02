using SkiaSharp;

namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     Draws IIIF images onto a SkiaSharp canvas. Each <see cref="Render" /> draws what is already loaded and
///     requests the tiles that are missing at the current position and zoom level;
///     <see cref="RepaintNeeded" /> says when to draw again.
/// </summary>
/// <remarks>
///     All members are thread-safe. Events are mostly raised on background threads, so a host has to switch
///     to its UI thread.
/// </remarks>
public sealed class ImageRenderer : IDisposable
{
    private static readonly SKSamplingOptions Smooth = new(SKFilterMode.Linear);

    // Linear filtering skips pixels when a bitmap is shrunk to less than half its size.
    private static readonly SKSamplingOptions Shrinking = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    private readonly IImageDataProvider _dataProvider;
    private readonly ImageRendererOptions _options;
    private readonly ImagePieceCache _cache;

    // Guards everything below, and the bitmaps in the cache: an evicted bitmap must not be in use.
    private readonly object _lock = new();
    private readonly Dictionary<ImagePieceKey, Load> _loads = [];
    private readonly HashSet<ImagePieceKey> _failed = [];
    private readonly HashSet<ImagePieceKey> _wanted = [];
    private readonly List<(ImagePiece Piece, string Server)> _pending = [];
    private PlacedImage[] _images = [];
    private bool _disposed;

    /// <summary>Creates a renderer without any images.</summary>
    public ImageRenderer(IImageDataProvider dataProvider, ImageRendererOptions? options = null)
    {
        _dataProvider = dataProvider ?? throw new ArgumentNullException(nameof(dataProvider));
        _options = options ?? new ImageRendererOptions();
        if (_options.CacheBudgetInBytes <= 0) throw new ArgumentOutOfRangeException(nameof(options), "CacheBudgetInBytes must be positive.");
        if (_options.MaxConcurrentLoads <= 0) throw new ArgumentOutOfRangeException(nameof(options), "MaxConcurrentLoads must be positive.");

        _cache = new ImagePieceCache(_options.CacheBudgetInBytes);
    }

    /// <summary>Raised when the images have changed or a tile has arrived, and the view should be drawn again.</summary>
    public event EventHandler? RepaintNeeded;

    /// <summary>
    ///     Raised when a tile or image couldn't be loaded. It isn't requested again until
    ///     <see cref="RetryFailed" /> is called.
    /// </summary>
    public event EventHandler<ImageLoadFailedEventArgs>? LoadFailed;

    /// <summary>Memory currently used by decoded tiles.</summary>
    public long CacheSizeInBytes
    {
        get
        {
            lock (_lock) return _cache.SizeInBytes;
        }
    }

    /// <summary>Whether tiles requested by the last <see cref="Render" /> are still on their way.</summary>
    public bool IsLoading
    {
        get
        {
            lock (_lock) return _loads.Count > 0;
        }
    }

    /// <summary>
    ///     Replaces the images to draw, the first one at the bottom. Tiles of the previous images stay cached
    ///     while there is room, so going back to the same <see cref="ImageTileSource" /> instance is fast.
    /// </summary>
    public void SetImages(IEnumerable<PlacedImage> images)
    {
        if (images is null) throw new ArgumentNullException(nameof(images));

        var copy = images.ToArray();
        if (copy.Any(x => x is not { Source: not null, Bounds: { Width: > 0, Height: > 0 } }))
            throw new ArgumentException("Every image needs a source and bounds with a positive size.", nameof(images));

        lock (_lock)
        {
            EnsureNotDisposed();
            _images = copy;
            _failed.Clear();
        }

        RepaintNeeded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    ///     Draws the images and requests missing tiles. Where a tile is missing, cached tiles of other zoom
    ///     levels fill in. Loads that are no longer visible are canceled. The background isn't cleared.
    /// </summary>
    /// <param name="canvas">The canvas to draw on, with one unit per screen pixel.</param>
    /// <param name="viewport">The visible part of the content.</param>
    public void Render(SKCanvas canvas, Viewport viewport)
    {
        if (canvas is null) throw new ArgumentNullException(nameof(canvas));

        lock (_lock)
        {
            EnsureNotDisposed();

            var visible = _images
                .Select(x => (Image: x, Pieces: viewport.IsEmpty ? [] : FindVisiblePieces(x, viewport)))
                .ToList();
            Request(visible.SelectMany(x => x.Pieces.Select(piece => (piece, GetDistanceFromCenter(x.Image, piece, viewport)))));

            using var paint = new SKPaint();
            foreach (var (image, pieces) in visible) Draw(canvas, viewport, image, pieces, paint);
        }
    }

    /// <summary>Requests everything that failed to load again, e.g. after the user has signed in.</summary>
    public void RetryFailed()
    {
        lock (_lock)
        {
            EnsureNotDisposed();
            _failed.Clear();
        }

        RepaintNeeded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    ///     Releases all decoded tiles, e.g. when the system runs low on memory. The next
    ///     <see cref="Render" /> requests the visible ones again.
    /// </summary>
    public void ClearCache()
    {
        lock (_lock) _cache.Clear();
    }

    /// <summary>Cancels all loads and releases the cached tiles.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;

            _disposed = true;
            _pending.Clear();
            foreach (var load in _loads.Values) Cancel(load);
            _loads.Clear();
            _cache.Clear();
        }
    }

    private static List<ImagePiece> FindVisiblePieces(PlacedImage image, Viewport viewport)
    {
        var (source, bounds) = image;
        var pixelsPerUnitX = source.Size.Width / bounds.Width;
        var pixelsPerUnitY = source.Size.Height / bounds.Height;
        var view = viewport.VisibleRegion;

        var left = (int)Math.Floor(Math.Clamp((view.X - bounds.X) * pixelsPerUnitX, 0, source.Size.Width));
        var top = (int)Math.Floor(Math.Clamp((view.Y - bounds.Y) * pixelsPerUnitY, 0, source.Size.Height));
        var right = (int)Math.Ceiling(Math.Clamp((view.X + view.Width - bounds.X) * pixelsPerUnitX, 0, source.Size.Width));
        var bottom = (int)Math.Ceiling(Math.Clamp((view.Y + view.Height - bounds.Y) * pixelsPerUnitY, 0, source.Size.Height));
        if (left >= right || top >= bottom) return [];

        // An image stretched unevenly needs enough pixels for the direction that is magnified more.
        var scale = viewport.Scale / Math.Min(pixelsPerUnitX, pixelsPerUnitY);
        if (source.IsTiled)
        {
            return source.GetTiles(source.SelectLevel(scale), new PixelRegion(left, top, right - left, bottom - top))
                .Select(x => ImagePiece.FromTile(source, x))
                .ToList();
        }

        return source.SelectRendition(scale) is { } rendition ? [ImagePiece.FromRendition(source, rendition)] : [];
    }

    private void Request(IEnumerable<(ImagePiece Piece, double Distance)> visible)
    {
        _wanted.Clear();
        _pending.Clear();

        // Pieces beyond the budget would push each other out of the cache and be requested forever.
        var bytes = 0L;
        foreach (var (piece, _) in visible.OrderBy(x => x.Distance))
        {
            if (_wanted.Contains(piece.Key)) continue; // the same image placed twice

            bytes += piece.ExpectedBytes;
            if (_wanted.Count > 0 && bytes > _options.CacheBudgetInBytes) break;

            _wanted.Add(piece.Key);
            if (!_cache.Contains(piece.Key) && !_loads.ContainsKey(piece.Key) && !_failed.Contains(piece.Key)) _pending.Add((piece, GetServer(piece.Url)));
        }

        foreach (var load in _loads.Values.Where(x => !_wanted.Contains(x.Piece.Key)).ToList())
        {
            _loads.Remove(load.Piece.Key);
            Cancel(load);
        }

        StartPendingLoads();
    }

    private void StartPendingLoads()
    {
        for (var i = 0; i < _pending.Count;)
        {
            var (piece, server) = _pending[i];
            if (_loads.Values.Count(x => x.Server == server) >= _options.MaxConcurrentLoads)
            {
                i++;
                continue;
            }

            _pending.RemoveAt(i);
            var load = new Load(piece, server, new CancellationTokenSource());
            _loads[load.Piece.Key] = load;
            _ = Task.Run(() => LoadAsync(load));
        }
    }

    private static string GetServer(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Authority : string.Empty;
    }

    // Cancel() would run the provider's cancellation callbacks right here, inside the lock.
    private static void Cancel(Load load)
    {
        load.Cancellation.CancelAfter(TimeSpan.Zero);
    }

    private async Task LoadAsync(Load load)
    {
        SKImage? image = null;
        Exception? error = null;
        try
        {
            var data = await _dataProvider.GetImageDataAsync(load.Piece.Url, load.Cancellation.Token).ConfigureAwait(false);
            if (!load.Cancellation.IsCancellationRequested) image = Decode(data, load.Piece.Url);
        }
        catch (Exception exception)
        {
            // Not rethrown: nobody awaits this task, so the host learns about it from LoadFailed.
            error = exception;
        }

        lock (_lock)
        {
            // A canceled load has already been removed, and possibly been replaced by a new one.
            var isCurrent = _loads.TryGetValue(load.Piece.Key, out var current) && ReferenceEquals(current, load);
            load.Cancellation.Dispose();
            if (!isCurrent)
            {
                image?.Dispose();
                return;
            }

            _loads.Remove(load.Piece.Key);
            if (image is not null) _cache.Add(load.Piece, image, _wanted);
            else _failed.Add(load.Piece.Key);
            StartPendingLoads();
        }

        if (error is null) RepaintNeeded?.Invoke(this, EventArgs.Empty);
        else LoadFailed?.Invoke(this, new ImageLoadFailedEventArgs(load.Piece.Key.Source, load.Piece.Url, error));
    }

    private static SKImage Decode(byte[] data, string url)
    {
        // SKImage.FromEncodedData would postpone decoding until the image is drawn, on the UI thread.
        using var encoded = SKData.CreateCopy(data);
        using var codec = SKCodec.Create(encoded);
        using var bitmap = codec is null ? null : SKBitmap.Decode(codec);
        if (bitmap is null) throw new InvalidDataException($"The response from '{url}' isn't an image that can be decoded.");
        if (codec!.EncodedOrigin != SKEncodedOrigin.TopLeft) return Orient(bitmap, codec.EncodedOrigin);

        bitmap.SetImmutable(); // lets the image share the pixels instead of copying them
        return SKImage.FromBitmap(bitmap);
    }

    /// <summary>
    ///     Turns or mirrors an image as its Exif data says, like browsers do. Phones store portrait photos lying on their side.
    /// </summary>
    private static SKImage Orient(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        var isSideways = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var width = isSideways ? bitmap.Height : bitmap.Width;
        var height = isSideways ? bitmap.Width : bitmap.Height;
        var matrix = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, width, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, width, -1, 0, height, 0, 0, 1),
            _ => new SKMatrix(0, 1, 0, -1, 0, height, 0, 0, 1)
        };

        using var oriented = new SKBitmap(bitmap.Info.WithSize(width, height));
        using (var canvas = new SKCanvas(oriented))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.SetMatrix(matrix);
            canvas.DrawBitmap(bitmap, 0, 0);
        }

        oriented.SetImmutable();
        return SKImage.FromBitmap(oriented);
    }

    private void Draw(SKCanvas canvas, Viewport viewport, PlacedImage image, List<ImagePiece> pieces, SKPaint paint)
    {
        if (pieces.Any(x => !_cache.Contains(x.Key)))
        {
            var view = new SKRect(0, 0, (float)viewport.Width, (float)viewport.Height);
            var substitutes = _cache.GetPieces(image.Source)
                .Where(x => GetScreenRect(image, x.Region, viewport).IntersectsWith(view))
                .OrderByDescending(x => x.Downsampling)
                .ToList();
            foreach (var piece in substitutes) DrawPiece(canvas, viewport, image, piece, paint);
        }

        foreach (var piece in pieces) DrawPiece(canvas, viewport, image, piece, paint);
    }

    private void DrawPiece(SKCanvas canvas, Viewport viewport, PlacedImage image, ImagePiece piece, SKPaint paint)
    {
        if (!_cache.TryGet(piece.Key, out var bitmap)) return;

        var target = GetScreenRect(image, piece.Region, viewport);
        var sampling = target.Width * 2 < bitmap.Width || target.Height * 2 < bitmap.Height ? Shrinking : Smooth;
        canvas.DrawImage(bitmap, target, sampling, paint);
    }

    // Tiles that share an edge get exactly the same coordinate for it, so no gap shows between them.
    private static SKRect GetScreenRect(PlacedImage image, PixelRegion region, Viewport viewport)
    {
        var (source, bounds) = image;
        return new SKRect(
            ToScreen(bounds.X, region.X, source.Size.Width, bounds.Width, viewport.X, viewport.Scale),
            ToScreen(bounds.Y, region.Y, source.Size.Height, bounds.Height, viewport.Y, viewport.Scale),
            ToScreen(bounds.X, region.X + region.Width, source.Size.Width, bounds.Width, viewport.X, viewport.Scale),
            ToScreen(bounds.Y, region.Y + region.Height, source.Size.Height, bounds.Height, viewport.Y, viewport.Scale));
    }

    private static float ToScreen(double origin, int pixel, int pixelLength, double length, double viewOrigin, double scale)
    {
        return (float)((origin + pixel * length / pixelLength - viewOrigin) * scale);
    }

    private static double GetDistanceFromCenter(PlacedImage image, ImagePiece piece, Viewport viewport)
    {
        var rect = GetScreenRect(image, piece.Region, viewport);
        var x = rect.MidX - viewport.Width / 2;
        var y = rect.MidY - viewport.Height / 2;
        return x * x + y * y;
    }

    private void EnsureNotDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ImageRenderer));
    }

    private sealed record Load(ImagePiece Piece, string Server, CancellationTokenSource Cancellation);
}
