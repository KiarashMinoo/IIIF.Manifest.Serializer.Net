using System.Net;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     Sends the cookies of the browser with each request. Follows redirects itself, so that every address gets its own
///     cookies and no others: Android can't list its cookies, so they can't be handed to .NET in advance.
/// </summary>
internal sealed class CookieHandler(ICookieJar cookies, SocketsHttpHandler innerHandler) : DelegatingHandler(innerHandler)
{
    private const int MaxRedirects = 20;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        for (var redirects = 0;; redirects++)
        {
            var url = request.RequestUri!;
            request.Headers.Remove("Cookie");
            var header = cookies.GetHeader(url);
            if (header.Length > 0) request.Headers.TryAddWithoutValidation("Cookie", header);

            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.Headers.TryGetValues("Set-Cookie", out var received))
                foreach (var cookie in received)
                    cookies.Store(url, cookie);

            if (redirects == MaxRedirects || GetRedirect(request, response) is not { } target) return response;

            response.Dispose();
            request.Headers.Authorization = null; // as .NET does, since the target can belong to someone else
            request.RequestUri = target;
        }
    }

    private static Uri? GetRedirect(HttpRequestMessage request, HttpResponseMessage response)
    {
        if (response.StatusCode is not (HttpStatusCode.Moved or HttpStatusCode.Found or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            || (request.Method != HttpMethod.Get && request.Method != HttpMethod.Head) || response.Headers.Location is not { } location) return null;

        var target = new Uri(request.RequestUri!, location);
        var isSafe = target.Scheme == Uri.UriSchemeHttps || (target.Scheme == Uri.UriSchemeHttp && request.RequestUri!.Scheme == Uri.UriSchemeHttp);
        return isSafe ? target : null;
    }
}
