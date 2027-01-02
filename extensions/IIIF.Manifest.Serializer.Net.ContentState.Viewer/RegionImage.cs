using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     Addresses of images that show only a part of a page, from the IIIF Image API.
/// </summary>
public static class RegionImage
{
    /// <summary>
    ///     Returns the address of the selected part as a JPEG, as large as the server allows. It is in the pixels of the image,
    ///     which often has another size than the canvas.
    /// </summary>
    /// <param name="manifest">The manifest that is shown.</param>
    /// <param name="target">The canvas, and optionally a part of it, e.g. <see cref="RegionSelection.Selected" />.</param>
    /// <param name="infoProvider">
    ///     Loads the <c>info.json</c> of an image if the manifest doesn't say enough about it, e.g. an
    ///     <see cref="HttpImageInfoProvider" />. Its exceptions reach the caller.
    /// </param>
    /// <param name="cancellationToken">Cancels loading.</param>
    /// <returns>
    ///     One address for each image on the canvas that the part touches, so usually one. Empty if the server can't cut images,
    ///     as with plain files and services of level 0.
    /// </returns>
    /// <exception cref="ArgumentException">The canvas isn't part of the manifest.</exception>
    public static async Task<IReadOnlyList<string>> GetUrlsAsync(Manifest manifest, CanvasTarget target, IImageInfoProvider infoProvider, CancellationToken cancellationToken = default)
    {
        if (manifest is null) throw new ArgumentNullException(nameof(manifest));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (infoProvider is null) throw new ArgumentNullException(nameof(infoProvider));

        var canvas = manifest.Items.OfType<Canvas>().FirstOrDefault(x => x.Id == target.CanvasId)
                     ?? throw new ArgumentException($"The manifest has no canvas '{target.CanvasId}'.", nameof(target));
        var urls = new List<string>();
        try
        {
            foreach (var image in canvas.GetPaintedImages().Where(x => x.Service is not null && (target.Region is not { } region || Overlaps(region, x.Bounds))))
            {
                var service = image.Service!;
                if (!HasSize(service) || !CanCut(service))
                    service = Service.FromInfoJson(await infoProvider.GetInfoJsonAsync($"{service.Id.TrimEnd('/')}/info.json", cancellationToken).ConfigureAwait(false));
                if (HasSize(service) && CanCut(service)) urls.Add(CreateUrl(service, target.Region, image.Bounds));
            }
        }
        catch (NotSupportedException)
        {
            return []; // Image API 1, which the viewers can't show either
        }

        return urls.AsReadOnly();
    }

    private static string CreateUrl(Service service, ContentRegion? region, ContentRegion bounds)
    {
        var source = ImageTileSource.FromService(service);
        var part = "full";
        if (region is { } selected)
        {
            var (left, width) = ToPixels(selected.X, selected.Width, bounds.X, bounds.Width, source.Size.Width);
            var (top, height) = ToPixels(selected.Y, selected.Height, bounds.Y, bounds.Height, source.Size.Height);
            if (width < source.Size.Width || height < source.Size.Height) part = FormattableString.Invariant($"{left},{top},{width},{height}");
        }

        // Version 2.0 only knows "full", which version 2.1 servers with a limit may refuse.
        var hasLimit = service.MaxWidth is not null || service.MaxHeight is not null || service.MaxArea is not null;
        var size = source.Version == ImageApiVersion.V2 && !hasLimit ? "full" : "max";
        return $"{source.Id.TrimEnd('/')}/{part}/{size}/0/default.jpg";
    }

    /// <summary>Converts one dimension from canvas units to the pixels that are at least partly inside.</summary>
    private static (int Start, int Length) ToPixels(double start, double length, double boundsStart, double boundsLength, int pixels)
    {
        // Absorbs rounding errors, which would otherwise add a row of pixels.
        const double tolerance = 1e-6;
        var scale = pixels / boundsLength;
        var first = Math.Clamp((int)Math.Floor((start - boundsStart) * scale + tolerance), 0, pixels - 1);
        var end = Math.Clamp((int)Math.Ceiling((start + length - boundsStart) * scale - tolerance), first + 1, pixels);
        return (first, end - first);
    }

    private static bool Overlaps(ContentRegion x, ContentRegion y)
    {
        return x.X < y.X + y.Width && y.X < x.X + x.Width && x.Y < y.Y + y.Height && y.Y < x.Y + x.Height;
    }

    private static bool HasSize(Service service)
    {
        return service.Width is > 0 && service.Height is > 0;
    }

    private static bool CanCut(Service service)
    {
        return ImageTileSource.FromService(service).ComplianceLevel >= ImageApiComplianceLevel.Level1
               || service.ExtraFeatures.Any(x => string.Equals(x.Value, ImageFeature.RegionByPx.Value, StringComparison.OrdinalIgnoreCase));
    }
}
