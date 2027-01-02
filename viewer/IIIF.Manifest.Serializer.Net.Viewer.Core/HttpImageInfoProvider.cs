using System.Net.Http;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Fetches <c>info.json</c> documents over HTTP. The caller owns the <see cref="HttpClient" />.
/// </summary>
/// <param name="httpClient">Sends the requests.</param>
/// <param name="retry">
///     Waits for busy servers; share it with the other parts that load from them. By default, a new one that waits up to
///     5 times.
/// </param>
public sealed class HttpImageInfoProvider(HttpClient httpClient, BusyServerRetry? retry = null) : IImageInfoProvider
{
    private readonly HttpClient _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    private readonly BusyServerRetry _retry = retry ?? new BusyServerRetry();

    /// <inheritdoc />
    /// <exception cref="HttpRequestException">The request failed or returned an unsuccessful status code.</exception>
    public async Task<string> GetInfoJsonAsync(string url, CancellationToken cancellationToken = default)
    {
        using var response = await _retry.SendAsync(url, SendAsync, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);

        async Task<HttpResponseMessage> SendAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.ParseAdd("application/ld+json, application/json;q=0.9");
            return await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
    }
}
