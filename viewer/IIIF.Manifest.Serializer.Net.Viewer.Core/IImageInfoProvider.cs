namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Fetches <c>info.json</c> documents. Implement this to add caching, authentication, or offline access.
/// </summary>
public interface IImageInfoProvider
{
    /// <summary>Returns the content of the <c>info.json</c> document at the given URL.</summary>
    Task<string> GetInfoJsonAsync(string url, CancellationToken cancellationToken = default);
}
