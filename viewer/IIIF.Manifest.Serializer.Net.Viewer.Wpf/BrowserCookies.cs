using System.Diagnostics;
using System.Net;
using Microsoft.Web.WebView2.Core;

namespace IIIF.Manifests.Serializer.Viewer.Wpf;

/// <summary>
///     Copies the cookies of the browser to a <see cref="CookieContainer" />.
/// </summary>
internal sealed class BrowserCookies
{
    // Cookies the browser doesn't have anymore, e.g. after signing out, have to go from the container as well.
    private Dictionary<(string Name, string Domain, string Path), Cookie> _copied = [];

    // The defaults of 20 cookies per domain and 4096 bytes are less than what browsers allow.
    public CookieContainer Container { get; } = new(3000, 180, 16 * 1024);

    public async Task UpdateAsync(CoreWebView2CookieManager manager)
    {
        Update((await manager.GetCookiesAsync(string.Empty)).Select(Convert).OfType<Cookie>());
    }

    public void Update(IEnumerable<Cookie> cookies)
    {
        var current = new Dictionary<(string, string, string), Cookie>();
        foreach (var cookie in cookies)
        {
            try
            {
                Add(cookie);
                current[(cookie.Name, cookie.Domain, cookie.Path)] = cookie;
            }
            catch (CookieException exception)
            {
                // Browsers accept characters that .NET doesn't. The other cookies may be all that is needed.
                Trace.TraceWarning($"Cookie '{cookie.Name}' of '{cookie.Domain}' can't be used outside the browser: {exception.Message}");
            }
        }

        foreach (var gone in _copied.Where(x => !current.ContainsKey(x.Key))) Expire(gone.Value);
        _copied = current;
    }

    public void Clear()
    {
        foreach (Cookie cookie in Container.GetAllCookies()) Expire(cookie);
        _copied = [];
    }

    private void Expire(Cookie cookie)
    {
        Add(new Cookie(cookie.Name, string.Empty, cookie.Path, cookie.Domain) { Secure = cookie.Secure, Expired = true });
    }

    private void Add(Cookie cookie)
    {
        if (cookie.Domain.StartsWith('.'))
        {
            Container.Add(cookie);
            return;
        }

        // Without a dot, the cookie is for this host only. .NET would send it to subdomains as well if it had a domain.
        var url = new UriBuilder(cookie.Secure ? Uri.UriSchemeHttps : Uri.UriSchemeHttp, cookie.Domain).Uri;
        Container.Add(url, new Cookie(cookie.Name, cookie.Value, cookie.Path)
        {
            Secure = cookie.Secure, HttpOnly = cookie.HttpOnly, Expires = cookie.Expires, Expired = cookie.Expired
        });
    }

    private static Cookie? Convert(CoreWebView2Cookie cookie)
    {
        try
        {
            return cookie.ToSystemNetCookie();
        }
        catch (CookieException exception)
        {
            Trace.TraceWarning($"Cookie '{cookie.Name}' of '{cookie.Domain}' can't be used outside the browser: {exception.Message}");
            return null;
        }
    }
}
