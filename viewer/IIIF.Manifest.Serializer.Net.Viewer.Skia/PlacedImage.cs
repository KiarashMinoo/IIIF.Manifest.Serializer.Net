namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     An image and where it goes in the content.
/// </summary>
/// <param name="Source">The image.</param>
/// <param name="Bounds">
///     The area the image fills, in content coordinates. For an image painted on a whole IIIF canvas that is
///     the canvas, whose size often differs from the image's pixel size.
/// </param>
public sealed record PlacedImage(ImageTileSource Source, ContentRegion Bounds)
{
    /// <summary>Places the image at the origin, at one content unit per image pixel.</summary>
    public PlacedImage(ImageTileSource source)
        : this(source, new ContentRegion(0, 0, (source ?? throw new ArgumentNullException(nameof(source))).Size.Width, source.Size.Height))
    {
    }
}
