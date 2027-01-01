using System.Diagnostics;
using System.Net;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     Cookies that were copied from a browser that can list them with their scope.
/// </summary>
internal sealed class ContainerCookieJar : ICookieJar
{
    public BrowserCookies Cookies { get; } = new();

    public string GetHeader(Uri url)
    {
        return Cookies.Container.GetCookieHeader(url);
    }

    public void Store(Uri url, string header)
    {
        try
        {
            Cookies.Container.SetCookies(url, header);
        }
        catch (CookieException exception)
        {
            Trace.TraceWarning($"A cookie of '{url.Host}' can't be used: {exception.Message}");
        }
    }
}
