using System.Runtime.CompilerServices;
using IIIF.Manifests.Serializer.Nodes;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Prepares the images of canvases for drawing. The result for each canvas is kept as long as the canvas
///     itself, so going back needs no requests, and a renderer recognizes the images it has cached. If images were added
///     to a canvas, removed, or moved on it in the meantime, the other ones are still kept. Canvases are
///     only read on the calling thread, so call this from the thread that uses the manifest.
/// </summary>
public sealed class CanvasImageLoader
{
    private readonly Func<Canvas, CanvasImage, Task<ResolvedImage>> _resolve;
    private readonly ContentAuthenticator? _authenticator;
    private readonly ConditionalWeakTable<Canvas, CanvasLoad> _loads = new();
    private readonly object _lock = new();

    /// <summary>
    ///     Creates a loader that doesn't know about restricted images: loading them fails like any other request.
    /// </summary>
    public CanvasImageLoader(TileSourceResolver resolver, TileSourceOptions? options = null)
    {
        if (resolver is null) throw new ArgumentNullException(nameof(resolver));

        _resolve = async (canvas, image) => new ResolvedImage(image.Service is { } service
            ? await resolver.ResolveAsync(service, options).ConfigureAwait(false)
            : ImageTileSource.FromImageFile(image.Resource.Id, GetFileSize(canvas, image)));
    }

    /// <summary>
    ///     Creates a loader that reports restricted images in <see cref="LoadedImages.Restricted" />, and checks them
    ///     again once the user has signed in or out. The authenticator also fetches the <c>info.json</c> documents,
    ///     since these can be restricted too.
    /// </summary>
    public CanvasImageLoader(ContentAuthenticator authenticator, TileSourceOptions? options = null)
    {
        _authenticator = authenticator ?? throw new ArgumentNullException(nameof(authenticator));
        var resolver = new RestrictedImageResolver(authenticator, options);
        _resolve = (canvas, image) => resolver.ResolveAsync(image, GetFileSize(canvas, image));
    }

    /// <summary>
    ///     Returns the images painted on the given canvases, the first one at the bottom, in the content coordinates
    ///     of the canvases' view, and tells which images are restricted.
    /// </summary>
    /// <remarks>
    ///     If one image can't be resolved, its exception reaches the caller. To still show the other canvases, load
    ///     each on its own. Failures aren't kept, so calling this again retries.
    /// </remarks>
    /// <param name="canvases">E.g. <see cref="CanvasView.Canvases" /> of the current view.</param>
    /// <param name="cancellationToken">Stops waiting. Requests continue, since other callers may need the result.</param>
    public async Task<LoadedImages> LoadAsync(IEnumerable<CanvasPlacement> canvases, CancellationToken cancellationToken = default)
    {
        if (canvases is null) throw new ArgumentNullException(nameof(canvases));

        cancellationToken.ThrowIfCancellationRequested();
        var placements = canvases.ToList();
        var loading = Task.WhenAll(placements.Select(x => GetImagesAsync(x.Canvas)));
        if (cancellationToken.CanBeCanceled)
        {
            var canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (cancellationToken.Register(() => canceled.TrySetResult(true)))
            {
                if (await Task.WhenAny(loading, canceled.Task).ConfigureAwait(false) != loading)
                {
                    ObserveFailure(loading);
                    throw new OperationCanceledException(cancellationToken);
                }
            }
        }

        var images = await loading.ConfigureAwait(false);
        var placed = placements
            .SelectMany((placement, i) => images[i].Select(x => (Placement: placement, x.Image, Bounds: placement.ToContent(x.Bounds))))
            .ToList();
        return new LoadedImages(
            placed.Where(x => x.Image.Source is not null)
                .Select(x => new PlacedImage(x.Image.Source!, x.Bounds)).ToList().AsReadOnly(),
            placed.Where(x => x.Image.Access is { Status: not AccessStatus.Granted })
                .Select(x => new RestrictedImage(x.Placement, x.Bounds, x.Image.Access!)).ToList().AsReadOnly());
    }

    /// <summary>
    ///     Starts resolving the images of canvases that will probably be shown soon, so that
    ///     <see cref="LoadAsync" /> has them ready. Failures are ignored here: <see cref="LoadAsync" /> tries again
    ///     and reports them. This fetches <c>info.json</c> documents, not tiles.
    /// </summary>
    /// <param name="canvases">E.g. the result of <see cref="CanvasNavigator.GetAdjacentCanvases" />.</param>
    public void Preload(IEnumerable<CanvasPlacement> canvases)
    {
        if (canvases is null) throw new ArgumentNullException(nameof(canvases));

        foreach (var placement in canvases) ObserveFailure(GetImagesAsync(placement.Canvas));
    }

    private Task<CanvasItem[]> GetImagesAsync(Canvas canvas)
    {
        lock (_lock)
        {
            var version = _authenticator?.Version ?? 0;
            IReadOnlyList<CanvasImage> images;
            try
            {
                images = canvas.GetPaintedImages();
            }
            catch (Exception exception)
            {
                return Task.FromException<CanvasItem[]>(exception);
            }

            var known = _loads.TryGetValue(canvas, out var existing) && existing.IsValid(version) ? existing : null;
            if (known is not null && known.Images.SequenceEqual(images)) return known.Items;

            _loads.Remove(canvas);
            var loading = ResolveImagesAsync(canvas, images, known);
            _loads.Add(canvas, new CanvasLoad(images, loading, version));
            return loading;
        }
    }

    private async Task<CanvasItem[]> ResolveImagesAsync(Canvas canvas, IReadOnlyList<CanvasImage> images, CanvasLoad? known)
    {
        return await Task.WhenAll(images.Select(async image =>
            new CanvasItem(known?.Find(image) ?? await _resolve(canvas, image).ConfigureAwait(false), image.Bounds))).ConfigureAwait(false);
    }

    private static PixelSize GetFileSize(Canvas canvas, CanvasImage image)
    {
        var canvasSize = CanvasGeometry.GetSize(canvas);
        return new PixelSize(
            image.Resource.Width is > 0 and var width ? width : canvasSize.Width,
            image.Resource.Height is > 0 and var height ? height : canvasSize.Height);
    }

    private static void ObserveFailure(Task task)
    {
        _ = task.ContinueWith(x => x.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    /// <summary>An image and its place in canvas coordinates.</summary>
    private sealed record CanvasItem(ResolvedImage Image, ContentRegion Bounds);

    /// <summary>What was loaded for a canvas, what was on it, and the state of the authenticator when that began.</summary>
    private sealed record CanvasLoad(IReadOnlyList<CanvasImage> Images, Task<CanvasItem[]> Items, int Version)
    {
        /// <summary>Returns what is known about an image that may have been moved since.</summary>
        public ResolvedImage? Find(CanvasImage image)
        {
            if (!Items.IsCompleted) return null;

            for (var i = 0; i < Images.Count; i++)
                if (ReferenceEquals(Images[i].Resource, image.Resource) && ReferenceEquals(Images[i].Service, image.Service)) return Items.Result[i].Image;

            return null;
        }

        public bool IsValid(int version)
        {
            if (Items.IsFaulted || Items.IsCanceled) return false;

            // Signing in or out only affects protected images. Until the load is done, it isn't known if there are any.
            return Version == version || (Items.IsCompleted && Items.Result.All(x => x.Image.Access is null));
        }
    }
}
