namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     One resolution of a tiled image: the full image divided by <see cref="ScaleFactor" /> and cut into
///     a grid of tiles.
/// </summary>
public sealed record PyramidLevel
{
    internal PyramidLevel(PixelSize imageSize, PixelSize tileSize, int scaleFactor)
    {
        ScaleFactor = scaleFactor;
        TileSize = tileSize;
        Size = new PixelSize(CeilingDivide(imageSize.Width, scaleFactor), CeilingDivide(imageSize.Height, scaleFactor));
        Columns = CeilingDivide(imageSize.Width, (long)tileSize.Width * scaleFactor);
        Rows = CeilingDivide(imageSize.Height, (long)tileSize.Height * scaleFactor);
    }

    /// <summary>How many full-resolution pixels one pixel of this level spans; 1 is full resolution.</summary>
    public int ScaleFactor { get; }

    /// <summary>Pixel size of the whole image at this level.</summary>
    public PixelSize Size { get; }

    /// <summary>Nominal tile size; edge tiles can be smaller.</summary>
    public PixelSize TileSize { get; }

    /// <summary>Number of tile columns.</summary>
    public int Columns { get; }

    /// <summary>Number of tile rows.</summary>
    public int Rows { get; }

    internal static int CeilingDivide(long value, long divisor)
    {
        return (int)((value + divisor - 1) / divisor);
    }
}
