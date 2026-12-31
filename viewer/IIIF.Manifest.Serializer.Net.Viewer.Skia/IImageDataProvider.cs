namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     Fetches encoded tiles and images. Implement this to add caching on disk, authentication, or offline
///     access.
/// </summary>
public interface IImageDataProvider
{
    /// <summary>
    ///     Returns the encoded image, e.g. a JPEG file, at the given URL. Called from background threads, for
    ///     several images at a time. The token is canceled when the image is no longer visible.
    /// </summary>
    Task<byte[]> GetImageDataAsync(string url, CancellationToken cancellationToken = default);
}
