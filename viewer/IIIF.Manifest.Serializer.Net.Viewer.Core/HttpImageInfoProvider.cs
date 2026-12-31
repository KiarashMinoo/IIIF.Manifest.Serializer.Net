using System.Net.Http;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Fetches <c>info.json</c> documents over HTTP. The caller owns the <see cref="HttpClient" />.
/// </summary>
public sealed class HttpImageInfoProvider(HttpClient httpClient) : IImageInfoProvider
{
    private readonly HttpClient _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));

    /// <inheritdoc />
    /// <exception cref="HttpRequestException">The request failed or returned an unsuccessful status code.</exception>
    public async Task<string> GetInfoJsonAsync(string url, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("application/ld+json, application/json;q=0.9");

        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
    }
}
