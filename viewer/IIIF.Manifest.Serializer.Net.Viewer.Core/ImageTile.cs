namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     One tile of a pyramid level.
/// </summary>
/// <param name="Key">The tile's position in the pyramid.</param>
/// <param name="Region">The part of the full-resolution image the tile covers.</param>
/// <param name="Size">
///     The pixel size of the tile's bitmap. Tiles on the right and bottom edges can be smaller than the
///     level's tile size.
/// </param>
/// <param name="Url">The Image API request URL.</param>
public sealed record ImageTile(TileKey Key, PixelRegion Region, PixelSize Size, string Url);
