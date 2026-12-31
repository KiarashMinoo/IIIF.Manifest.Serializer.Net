using IIIF.Manifests.Serializer.Properties;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Builds <c>{id}/{region}/{size}/{rotation}/{quality}.{format}</c> URLs in the canonical syntax of the
///     service's Image API version, which is what static (level 0) services store their files under.
/// </summary>
internal sealed class ImageRequestUrlBuilder(string serviceId, ImageApiVersion version, PixelSize imageSize, TileSourceOptions options)
{
    private readonly string _baseUrl = serviceId.TrimEnd('/');
    private readonly string _suffix = $"0/{options.Quality.Value}.{ToFileExtension(options.Format)}";

    /// <summary>
    ///     Builds the URL of a region at a given size.
    /// </summary>
    /// <param name="region">Region of the full-resolution image.</param>
    /// <param name="size">Pixel size to request.</param>
    /// <param name="widthOnly">Uses <c>w,</c> even in 3.0, for services that don't support <c>w,h</c>.</param>
    public string Build(PixelRegion region, PixelSize size, bool widthOnly = false)
    {
        var isWholeImage = region == new PixelRegion(0, 0, imageSize.Width, imageSize.Height);
        if (isWholeImage && size == imageSize) return BuildLargest(version == ImageApiVersion.V2 ? "full" : "max");

        var regionSegment = isWholeImage ? "full" : FormattableString.Invariant($"{region.X},{region.Y},{region.Width},{region.Height}");
        var sizeSegment = version == ImageApiVersion.V2 || widthOnly
            ? FormattableString.Invariant($"{size.Width},")
            : FormattableString.Invariant($"{size.Width},{size.Height}");
        return $"{_baseUrl}/{regionSegment}/{sizeSegment}/{_suffix}";
    }

    public string BuildLargest(string sizeKeyword)
    {
        return $"{_baseUrl}/full/{sizeKeyword}/{_suffix}";
    }

    // ImageFormat's well-known values are media types, while URLs need the Image API's short names.
    private static string ToFileExtension(ImageFormat format)
    {
        var value = format.Value.ToLowerInvariant();
        return value switch
        {
            "image/jpeg" or "jpeg" => "jpg",
            "image/tiff" or "tiff" => "tif",
            _ => value.Substring(value.LastIndexOf('/') + 1)
        };
    }
}
