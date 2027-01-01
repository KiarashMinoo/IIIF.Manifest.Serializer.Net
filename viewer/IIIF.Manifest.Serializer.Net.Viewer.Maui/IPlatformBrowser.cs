namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     What signing in needs from the browser of a platform, beyond what <see cref="WebView" /> offers. Used from the UI
///     thread.
/// </summary>
internal interface IPlatformBrowser : IDisposable
{
    /// <summary>The browser's cookies, as of the last <see cref="UpdateCookiesAsync" /> or later.</summary>
    ICookieJar Cookies { get; }

    /// <summary>Opens a page in a view that is on screen and empty.</summary>
    /// <param name="view">Where to open it.</param>
    /// <param name="url">The page.</param>
    /// <param name="close">Called when a script wants to close the window.</param>
    Task OpenAsync(WebView view, string url, Action close);

    /// <summary>Loads the token service out of sight and returns its message.</summary>
    Task<string> GetTokenMessageAsync(AccessTokenRequest request, CancellationToken cancellationToken);

    /// <summary>Makes cookies that the browser has received available in <see cref="Cookies" />.</summary>
    Task UpdateCookiesAsync();

    /// <summary>Deletes all cookies.</summary>
    Task ClearCookiesAsync();
}
