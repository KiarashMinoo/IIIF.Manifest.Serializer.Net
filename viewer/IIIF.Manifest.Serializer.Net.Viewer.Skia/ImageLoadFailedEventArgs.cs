namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     Describes a tile or image that couldn't be loaded.
/// </summary>
public sealed class ImageLoadFailedEventArgs(ImageTileSource source, string url, Exception exception) : EventArgs
{
    /// <summary>The image it belongs to.</summary>
    public ImageTileSource Source { get; } = source;

    /// <summary>The URL that was requested.</summary>
    public string Url { get; } = url;

    /// <summary>What went wrong while fetching or decoding.</summary>
    public Exception Exception { get; } = exception;
}
