namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     Cache key of a tile, or of a whole-image rendition when <see cref="Tile" /> is null. Images are told
///     apart by their tile source instance, so sources of the same image with different formats don't mix.
/// </summary>
internal readonly record struct ImagePieceKey(ImageTileSource Source, TileKey? Tile, PixelSize Size);

/// <summary>
///     The unit of loading and drawing: a tile, or the whole image at one size.
/// </summary>
internal sealed record ImagePiece(ImagePieceKey Key, PixelRegion Region, string Url)
{
    /// <summary>Full-resolution pixels per bitmap pixel; the lower, the sharper.</summary>
    public double Downsampling => (double)Region.Width / Key.Size.Width;

    /// <summary>Size of the bitmap once decoded, at 4 bytes per pixel.</summary>
    public long ExpectedBytes => 4L * Key.Size.Width * Key.Size.Height;

    public static ImagePiece FromTile(ImageTileSource source, ImageTile tile)
    {
        return new ImagePiece(new ImagePieceKey(source, tile.Key, tile.Size), tile.Region, tile.Url);
    }

    public static ImagePiece FromRendition(ImageTileSource source, ImageRendition rendition)
    {
        return new ImagePiece(new ImagePieceKey(source, null, rendition.Size), new PixelRegion(0, 0, source.Size.Width, source.Size.Height), rendition.Url);
    }
}
