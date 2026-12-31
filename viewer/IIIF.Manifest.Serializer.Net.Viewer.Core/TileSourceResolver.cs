using IIIF.Manifests.Serializer.Properties.Services;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Creates tile sources from the service blocks embedded in a manifest, fetching <c>info.json</c> only
///     when the block doesn't say enough.
/// </summary>
public sealed class TileSourceResolver(IImageInfoProvider infoProvider)
{
    private readonly IImageInfoProvider _infoProvider = infoProvider ?? throw new ArgumentNullException(nameof(infoProvider));

    /// <summary>
    ///     Whether an embedded service block has to be completed from <c>info.json</c>: it lacks the image's
    ///     dimensions, or lists neither <c>tiles</c> nor <c>sizes</c>.
    /// </summary>
    public static bool RequiresInfoJson(Service service)
    {
        if (service is null) throw new ArgumentNullException(nameof(service));

        return service.Width is not > 0 || service.Height is not > 0 || (service.Tiles.Count == 0 && service.Sizes.Count == 0);
    }

    /// <summary>
    ///     Creates the tile source for an embedded service block. A failed <c>info.json</c> request isn't
    ///     hidden: the provider's exception reaches the caller.
    /// </summary>
    public async Task<ImageTileSource> ResolveAsync(Service service, TileSourceOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (!RequiresInfoJson(service)) return ImageTileSource.FromService(service, options);

        var json = await _infoProvider.GetInfoJsonAsync(GetInfoJsonUrl(service), cancellationToken).ConfigureAwait(false);
        return ImageTileSource.FromInfoJson(json, options);
    }

    internal static string GetInfoJsonUrl(Service service)
    {
        if (string.IsNullOrWhiteSpace(service.Id)) throw new ArgumentException("The image service has no id.", nameof(service));

        return $"{service.Id.TrimEnd('/')}/info.json";
    }
}
