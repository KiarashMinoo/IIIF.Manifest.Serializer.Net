using System.Net;
using System.Net.Http;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace IIIF.Manifests.Serializer.Viewer.Wpf;

/// <summary>
///     Opens the pages that signing in needs in a WebView2 browser. The browser starts when it is first needed.
///     <see cref="ViewerConnection.CreateWithSignIn" /> sets this up; use the class directly to combine it with an
///     <see cref="HttpClient" /> of your own, which must use <see cref="Cookies" />.
/// </summary>
/// <remarks>
///     Create and dispose it on the UI thread. The other members can be called from any thread. They throw a
///     <see cref="WebView2RuntimeNotFoundException" /> on computers without the WebView2 runtime, which is part of
///     Windows 11.
/// </remarks>
public sealed class WebViewAuthenticationHost : IAuthenticationHost, IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly WebViewAuthenticationOptions _options;
    private readonly BrowserCookies _cookies = new();
    private readonly HttpClient _httpClient;

    // Only used on the UI thread.
    private Task<TokenPage>? _page;
    private bool _disposed;

    /// <summary>Creates a host. The browser isn't started yet.</summary>
    public WebViewAuthenticationHost(WebViewAuthenticationOptions? options = null)
    {
        _options = options ?? new WebViewAuthenticationOptions();
        if (!Uri.TryCreate(_options.Origin, UriKind.Absolute, out var origin) || (origin.Scheme != Uri.UriSchemeHttps && origin.Scheme != Uri.UriSchemeHttp))
            throw new ArgumentException("Origin must be an http or https URL.", nameof(options));
        if (string.IsNullOrWhiteSpace(_options.UserDataFolder)) throw new ArgumentException("UserDataFolder is required.", nameof(options));

        Origin = origin.GetLeftPart(UriPartial.Authority);
        _httpClient = ViewerConnection.CreateHttpClient(new SocketsHttpHandler { CookieContainer = Cookies });
    }

    /// <summary>Use this as <see cref="AuthenticationOptions.Origin" />.</summary>
    public string Origin { get; }

    /// <summary>
    ///     The browser's cookies, updated whenever a window is closed or a token has arrived. Use this container in the
    ///     <see cref="HttpClient" /> instances that load images and documents.
    /// </summary>
    public CookieContainer Cookies => _cookies.Container;

    /// <inheritdoc />
    public Task OpenWindowAsync(string url, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);

        return RunAsync(async () =>
        {
            var page = await GetPageAsync();
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await page.OpenWindowAsync(url, _options.GetOwner(), cancellationToken);
            }
            finally
            {
                await _cookies.UpdateAsync(page.CookieManager);
            }

            return true;
        }, cancellationToken);
    }

    /// <inheritdoc />
    public Task<string> GetTokenMessageAsync(AccessTokenRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return RunAsync(async () =>
        {
            var page = await GetPageAsync();
            // The browser can remember the user from an earlier run, and then no window has been opened.
            await _cookies.UpdateAsync(page.CookieManager);
            if (request.JsonUrl is { } jsonUrl) return await GetJsonAsync(jsonUrl, cancellationToken);

            var message = await page.GetTokenMessageAsync(request, cancellationToken);
            await _cookies.UpdateAsync(page.CookieManager);
            return message;
        }, cancellationToken);
    }

    /// <summary>
    ///     Deletes all cookies of the browser and of <see cref="Cookies" />, e.g. when another person takes over the
    ///     computer. Tokens are kept by the <see cref="ContentAuthenticator" />: sign out there first.
    /// </summary>
    public Task ClearCookiesAsync()
    {
        return RunAsync(async () =>
        {
            var page = await GetPageAsync();
            page.CookieManager.DeleteAllCookies();
            _cookies.Clear();
            return true;
        }, CancellationToken.None);
    }

    /// <summary>Closes the browser.</summary>
    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        _httpClient.Dispose();
        if (_page is { IsCompletedSuccessfully: true }) _page.Result.Dispose();
        _page = null;
    }

    // Auth 1.0 servers often predate the SameSite rules for cookies, so a frame wouldn't send the cookies that a plain request does.
    private async Task<string> GetJsonAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(url, cancellationToken);
        return await response.Content.ReadAsStringAsync(cancellationToken); // an error is a message, too
    }

    private async Task<T> RunAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        return await (await _dispatcher.InvokeAsync(action, DispatcherPriority.Normal, cancellationToken).Task.ConfigureAwait(false)).ConfigureAwait(false);
    }

    private async Task<TokenPage> GetPageAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Not started again for every image: they all wait for the same task.
        if (_page is null or { IsFaulted: true } or { IsCompletedSuccessfully: true, Result.HasFailed: true })
            _page = TokenPage.CreateAsync(_options.UserDataFolder, Origin);

        var page = await _page;
        if (!_disposed) return page;

        page.Dispose();
        throw new ObjectDisposedException(nameof(WebViewAuthenticationHost));
    }
}
