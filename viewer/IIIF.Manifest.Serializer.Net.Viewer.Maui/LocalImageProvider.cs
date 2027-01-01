using IIIF.Manifests.Serializer.Viewer.Skia;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>Returns the image files that are at hand, and fetches all others.</summary>
internal sealed class LocalImageProvider(IDictionary<string, byte[]> images, IImageDataProvider other) : IImageDataProvider
{
    public Task<byte[]> GetImageDataAsync(string url, CancellationToken cancellationToken = default)
    {
        return images.TryGetValue(url, out var image) ? Task.FromResult(image) : other.GetImageDataAsync(url, cancellationToken);
    }
}
