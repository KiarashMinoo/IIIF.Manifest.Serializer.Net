namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Identifies one tile within an <see cref="ImageTileSource" />. Has value equality, so it can be used
///     as a cache key.
/// </summary>
/// <param name="ScaleFactor">Scale factor of the tile's <see cref="PyramidLevel" />.</param>
/// <param name="Column">Zero-based column, from the left.</param>
/// <param name="Row">Zero-based row, from the top.</param>
public readonly record struct TileKey(int ScaleFactor, int Column, int Row);
