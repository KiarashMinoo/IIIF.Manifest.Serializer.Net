using Microsoft.Extensions.FileProviders;

namespace IIIF.Manifests.Serializer.ImageServer;

/// <summary>What the image server offers, and how much it may use for that.</summary>
public sealed class ImageServerOptions
{
    /// <summary>Folder with the images, including its subfolders. A relative path starts at the content root of the application.</summary>
    public string? Folder { get; set; }

    /// <summary>Where the images come from instead of <see cref="Folder" />, for example embedded files or a cloud storage.</summary>
    public IFileProvider? Files { get; set; }

    /// <summary>Width and height of the tiles that viewers are told to request.</summary>
    public int TileSize { get; set; } = 512;

    /// <summary>
    ///     Longest side of an image that is sent, in pixels. Larger images can still be seen completely, but in full
    ///     resolution only in parts.
    /// </summary>
    public int MaxSideLength { get; set; } = 4096;

    /// <summary>Quality of JPEG and WebP images, from 1 to 100.</summary>
    public int EncodingQuality { get; set; } = 85;

    /// <summary>
    ///     Memory for decoded images, in bytes. They are kept for a short time, because a viewer requests many tiles of the same
    ///     image. An image that needs more than this, at 5 bytes per pixel, isn't served.
    /// </summary>
    public long DecodedMemoryLimit { get; set; } = 512L * 1024 * 1024;

    /// <summary>Memory for finished tiles, in bytes. 0 turns this cache off.</summary>
    public long TileMemoryLimit { get; set; } = 128L * 1024 * 1024;

    /// <summary>How many images are produced at the same time. Further requests wait.</summary>
    public int MaxConcurrentRequests { get; set; } = Environment.ProcessorCount;

    /// <summary>How many requests can wait. Further ones are answered with 503.</summary>
    public int MaxWaitingRequests { get; set; } = 1000;

    /// <summary>
    ///     The <c>Cache-Control</c> header of successful answers. The default only allows the browser to keep them; use
    ///     <c>public</c> for a CDN, if everybody may see the images.
    /// </summary>
    public string CacheControl { get; set; } = "private, max-age=3600";

    internal void Validate()
    {
        if (Folder is null == Files is null) throw new InvalidOperationException($"Set either {nameof(Folder)} or {nameof(Files)} of the image server.");

        // WebP can't be larger than this.
        ThrowIfOutside(MaxSideLength, 1, 16383, nameof(MaxSideLength));
        ThrowIfOutside(TileSize, 1, MaxSideLength, nameof(TileSize));
        ThrowIfOutside(EncodingQuality, 1, 100, nameof(EncodingQuality));
        ThrowIfOutside(DecodedMemoryLimit, 1, long.MaxValue, nameof(DecodedMemoryLimit));
        ThrowIfOutside(TileMemoryLimit, 0, long.MaxValue, nameof(TileMemoryLimit));
        ThrowIfOutside(MaxConcurrentRequests, 1, int.MaxValue, nameof(MaxConcurrentRequests));
        ThrowIfOutside(MaxWaitingRequests, 0, int.MaxValue, nameof(MaxWaitingRequests));
    }

    private static void ThrowIfOutside(long value, long min, long max, string name)
    {
        if (value < min || value > max) throw new InvalidOperationException($"{name} of the image server has to be from {min} to {max}, but is {value}.");
    }
}
