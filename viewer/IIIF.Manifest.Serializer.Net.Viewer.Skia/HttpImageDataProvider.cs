using System.Net.Http;

namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     Fetches tiles and images over HTTP. The caller owns the <see cref="HttpClient" />.
/// </summary>
/// <param name="httpClient">Sends the requests.</param>
/// <param name="retry">
///     Waits for busy servers; share it with the other parts that load from them. By default, a new one that waits up to
///     5 times.
/// </param>
public sealed class HttpImageDataProvider(HttpClient httpClient, BusyServerRetry? retry = null) : IImageDataProvider
{
    private readonly HttpClient _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    private readonly BusyServerRetry _retry = retry ?? new BusyServerRetry();

    /// <inheritdoc />
    /// <exception cref="HttpRequestException">The request failed or returned an unsuccessful status code.</exception>
    public async Task<byte[]> GetImageDataAsync(string url, CancellationToken cancellationToken = default)
    {
        using var response = await _retry.SendAsync(url, () => _httpClient.GetAsync(url, cancellationToken), cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
    }
}
