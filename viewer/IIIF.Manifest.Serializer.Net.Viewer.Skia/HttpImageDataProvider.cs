using System.Net.Http;

namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     Fetches tiles and images over HTTP. The caller owns the <see cref="HttpClient" />.
/// </summary>
public sealed class HttpImageDataProvider(HttpClient httpClient) : IImageDataProvider
{
    private readonly HttpClient _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));

    /// <inheritdoc />
    /// <exception cref="HttpRequestException">The request failed or returned an unsuccessful status code.</exception>
    public async Task<byte[]> GetImageDataAsync(string url, CancellationToken cancellationToken = default)
    {
        using var response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
    }
}
