namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>Stands in where MAUI has no browser, e.g. in unit tests of an application.</summary>
internal sealed class PlatformBrowser : IPlatformBrowser
{
    public PlatformBrowser(WebViewAuthenticationOptions options)
    {
        throw new PlatformNotSupportedException("Signing in needs an application for Android, iOS, macOS, or Windows.");
    }

    public ICookieJar Cookies => throw new PlatformNotSupportedException();

    public Task OpenAsync(WebView view, string url, Action close)
    {
        throw new PlatformNotSupportedException();
    }

    public Task<string> GetTokenMessageAsync(AccessTokenRequest request, CancellationToken cancellationToken)
    {
        throw new PlatformNotSupportedException();
    }

    public Task UpdateCookiesAsync()
    {
        throw new PlatformNotSupportedException();
    }

    public Task ClearCookiesAsync()
    {
        throw new PlatformNotSupportedException();
    }

    public void Dispose()
    {
    }
}
