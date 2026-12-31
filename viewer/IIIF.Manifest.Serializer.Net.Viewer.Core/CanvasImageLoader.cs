using System.Runtime.CompilerServices;
using IIIF.Manifests.Serializer.Nodes;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Prepares the images of canvases for drawing. The result for each canvas is kept as long as the canvas
///     itself, so going back needs no requests, and a renderer recognizes the images it has cached. Canvases are
///     only read on the calling thread, so call this from the thread that uses the manifest.
/// </summary>
public sealed class CanvasImageLoader(TileSourceResolver resolver, TileSourceOptions? options = null)
{
    private readonly TileSourceResolver _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
    private readonly ConditionalWeakTable<Canvas, Task<PlacedImage[]>> _imagesByCanvas = new();
    private readonly object _lock = new();

    /// <summary>
    ///     Returns the images painted on the given canvases, the first one at the bottom, in the content coordinates
    ///     of the canvases' view.
    /// </summary>
    /// <remarks>
    ///     If one image can't be resolved, its exception reaches the caller. To still show the other canvases, load
    ///     each on its own. Failures aren't kept, so calling this again retries.
    /// </remarks>
    /// <param name="canvases">E.g. <see cref="CanvasView.Canvases" /> of the current view.</param>
    /// <param name="cancellationToken">Stops waiting. Requests continue, since other callers may need the result.</param>
    public async Task<IReadOnlyList<PlacedImage>> LoadAsync(IEnumerable<CanvasPlacement> canvases, CancellationToken cancellationToken = default)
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
        return placements.Zip(images, (placement, items) => items.Select(x => x with { Bounds = placement.ToContent(x.Bounds) }))
            .SelectMany(x => x).ToList().AsReadOnly();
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

    private Task<PlacedImage[]> GetImagesAsync(Canvas canvas)
    {
        lock (_lock)
        {
            if (_imagesByCanvas.TryGetValue(canvas, out var existing) && !existing.IsFaulted && !existing.IsCanceled) return existing;

            _imagesByCanvas.Remove(canvas);
            var loading = ResolveImagesAsync(canvas);
            _imagesByCanvas.Add(canvas, loading);
            return loading;
        }
    }

    // Bounds are in canvas coordinates here.
    private async Task<PlacedImage[]> ResolveImagesAsync(Canvas canvas)
    {
        return await Task.WhenAll(canvas.GetPaintedImages().Select(async image =>
            new PlacedImage(await ResolveAsync(canvas, image).ConfigureAwait(false), image.Bounds))).ConfigureAwait(false);
    }

    private async Task<ImageTileSource> ResolveAsync(Canvas canvas, CanvasImage image)
    {
        if (image.Service is { } service) return await _resolver.ResolveAsync(service, options).ConfigureAwait(false);

        var canvasSize = CanvasGeometry.GetSize(canvas);
        return ImageTileSource.FromImageFile(image.Resource.Id, new PixelSize(
            image.Resource.Width is > 0 and var width ? width : canvasSize.Width,
            image.Resource.Height is > 0 and var height ? height : canvasSize.Height));
    }

    private static void ObserveFailure(Task task)
    {
        _ = task.ContinueWith(x => x.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
