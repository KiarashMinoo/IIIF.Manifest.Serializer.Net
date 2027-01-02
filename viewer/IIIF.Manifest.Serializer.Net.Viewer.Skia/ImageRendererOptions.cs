namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     Resource limits of an <see cref="ImageRenderer" />.
/// </summary>
public sealed record ImageRendererOptions
{
    /// <summary>
    ///     Memory for decoded tiles, in bytes; 256 MiB by default. Filling a 4K screen takes 32 to 128 MiB,
    ///     depending on the zoom level. If the visible tiles alone need more than the budget, only those
    ///     closest to the center are loaded.
    /// </summary>
    public long CacheBudgetInBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>
    ///     How many tiles of the same server are fetched and decoded at the same time. Each server counts on its own, so
    ///     that waiting for a busy one doesn't hold up the others.
    /// </summary>
    public int MaxConcurrentLoads { get; init; } = 6;
}
