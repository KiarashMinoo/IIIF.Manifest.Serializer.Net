using System.Net.Http;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Adds the user's Auth 1.0 token to requests for restricted images, and renews it when it has expired. Use it in
///     the <see cref="HttpClient" /> that loads images. Auth 2.0 tokens are never added: the specification reserves them
///     for the probe service, and the images are protected by cookies.
/// </summary>
/// <param name="authenticator">Knows the restricted images it has checked, and their tokens.</param>
/// <param name="innerHandler">Sends the requests, with the cookies of the <see cref="IAuthenticationHost" />.</param>
public sealed class AccessTokenHandler(ContentAuthenticator authenticator, HttpMessageHandler innerHandler)
    : DelegatingHandler(innerHandler ?? throw new ArgumentNullException(nameof(innerHandler)))
{
    private readonly ContentAuthenticator _authenticator = authenticator ?? throw new ArgumentNullException(nameof(authenticator));

    internal static void AddToken(HttpRequestMessage request, string token)
    {
        // Not parsed as a header value: a token with unexpected characters is the server's own choice.
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        if (request.RequestUri is { IsAbsoluteUri: true } url && !request.Headers.Contains("Authorization")
                                                             && await _authenticator.FindTokenAsync(url, cancellationToken).ConfigureAwait(false) is { } token)
            AddToken(request, token);

        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
