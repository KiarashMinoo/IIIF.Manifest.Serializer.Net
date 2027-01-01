namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     Opens the pages that signing in needs in the browser of the platform. The browser starts when it is first needed.
///     <see cref="ViewerConnection.CreateWithSignIn" /> sets this up; use the class directly to combine it with an
///     <see cref="HttpClient" /> of your own, which must use <see cref="CreateHandler" />.
/// </summary>
/// <remarks>Create and dispose it on the UI thread. The other members can be called from any thread.</remarks>
public sealed class WebViewAuthenticationHost : IAuthenticationHost, IDisposable
{
    private readonly IDispatcher _dispatcher;
    private readonly WebViewAuthenticationOptions _options;
    private readonly IPlatformBrowser _browser;
    private readonly HttpClient _httpClient;
    private bool _disposed;

    /// <summary>Creates a host. The browser isn't started yet.</summary>
    /// <exception cref="PlatformNotSupportedException">This isn't Android, iOS, macOS, or Windows.</exception>
    public WebViewAuthenticationHost(WebViewAuthenticationOptions? options = null)
        : this(options ?? new WebViewAuthenticationOptions(), x => new PlatformBrowser(x))
    {
    }

    internal WebViewAuthenticationHost(WebViewAuthenticationOptions options, Func<WebViewAuthenticationOptions, IPlatformBrowser> createBrowser)
    {
        if (!Uri.TryCreate(options.Origin, UriKind.Absolute, out var origin) || (origin.Scheme != Uri.UriSchemeHttps && origin.Scheme != Uri.UriSchemeHttp))
            throw new ArgumentException("Origin must be an http or https URL.", nameof(options));
        if (string.IsNullOrWhiteSpace(options.UserDataFolder)) throw new ArgumentException("UserDataFolder is required.", nameof(options));

        _dispatcher = Dispatcher.GetForCurrentThread() ?? throw new InvalidOperationException("Create this on the UI thread.");
        Origin = origin.GetLeftPart(UriPartial.Authority);
        _options = options with { Origin = Origin };
        _browser = createBrowser(_options);
        _httpClient = ViewerConnection.CreateHttpClient(CreateHandler());
    }

    /// <summary>Use this as <see cref="AuthenticationOptions.Origin" />.</summary>
    public string Origin { get; }

    /// <summary>
    ///     Creates a handler that sends the browser's cookies. Use it in the <see cref="HttpClient" /> instances that load
    ///     images and documents. The caller owns it.
    /// </summary>
    public HttpMessageHandler CreateHandler()
    {
        var handler = ViewerConnection.CreateHandler();
        handler.UseCookies = false;
        handler.AllowAutoRedirect = false;
        return new CookieHandler(_browser.Cookies, handler);
    }

    /// <inheritdoc />
    public Task OpenWindowAsync(string url, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);

        return RunAsync(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var navigation = _options.GetNavigation() ?? throw new InvalidOperationException("There is no window to show the sign-in page in. Set GetNavigation.");
            try
            {
                await new SignInPage(_options.CloseText).ShowAsync(navigation, url, _browser.OpenAsync, cancellationToken);
            }
            finally
            {
                await _browser.UpdateCookiesAsync();
            }

            return true;
        });
    }

    /// <inheritdoc />
    public Task<string> GetTokenMessageAsync(AccessTokenRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return RunAsync(async () =>
        {
            // The browser can remember the user from an earlier run, and then no page has been opened.
            await _browser.UpdateCookiesAsync();
            cancellationToken.ThrowIfCancellationRequested();
            if (request.JsonUrl is { } jsonUrl) return await GetJsonAsync(jsonUrl, cancellationToken);

            var message = await _browser.GetTokenMessageAsync(request, cancellationToken);
            await _browser.UpdateCookiesAsync();
            return message;
        });
    }

    /// <summary>
    ///     Deletes all cookies of the browser, e.g. when another person takes over the device. On Android, iOS, and macOS
    ///     that includes those of all other web views of the application. Tokens are kept by the
    ///     <see cref="ContentAuthenticator" />: sign out there first.
    /// </summary>
    public Task ClearCookiesAsync()
    {
        return RunAsync(async () =>
        {
            await _browser.ClearCookiesAsync();
            return true;
        });
    }

    /// <summary>Closes the browser.</summary>
    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        _httpClient.Dispose();
        _browser.Dispose();
    }

    // Auth 1.0 servers often predate the SameSite rules for cookies, so a frame wouldn't send the cookies that a plain request does.
    private async Task<string> GetJsonAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(url, cancellationToken);
        return await response.Content.ReadAsStringAsync(cancellationToken); // an error is a message, too
    }

    private Task<T> RunAsync<T>(Func<Task<T>> action)
    {
        return _dispatcher.DispatchAsync(() =>
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return action();
        });
    }
}
