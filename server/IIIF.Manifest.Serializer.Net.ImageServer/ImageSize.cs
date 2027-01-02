namespace IIIF.Manifests.Serializer.ImageServer;

/// <summary>Width and height in pixels.</summary>
public readonly record struct ImageSize(int Width, int Height)
{
    /// <summary>The size when one pixel stands for <paramref name="factor" /> x <paramref name="factor" /> pixels; a partial one counts as well.</summary>
    internal ImageSize ReducedBy(int factor)
    {
        return new ImageSize((Width - 1) / factor + 1, (Height - 1) / factor + 1);
    }

    internal long DecodedBytes => 4L * Width * Height;
}
