using System.Net;
using Microsoft.Web.WebView2.Core;
using WebView2 = Microsoft.UI.Xaml.Controls.WebView2;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     WebView2, with a data folder of its own.
/// </summary>
internal sealed class PlatformBrowser(WebViewAuthenticationOptions options) : IPlatformBrowser
{
    private const string PostFunction = "chrome.webview.postMessage";

    // Windows takes this as the parent of windows that are never shown.
    private static readonly ulong MessageOnlyWindow = unchecked((ulong)-3L);

    private readonly ContainerCookieJar _cookies = new();

    // As long as this invisible page exists, so does the browser with its session cookies.
    private Task<CoreWebView2Controller>? _keeper;
    private bool _disposed;

    public ICookieJar Cookies => _cookies;

    public async Task OpenAsync(WebView view, string url, Action close)
    {
        var keeper = await GetKeeperAsync();
        var browser = (WebView2)(view.Handler?.PlatformView ?? throw new InvalidOperationException("The sign-in page isn't on screen."));
        await browser.EnsureCoreWebView2Async(keeper.CoreWebView2.Environment);
        browser.CoreWebView2.Settings.AreHostObjectsAllowed = false;
        browser.CoreWebView2.WebMessageReceived += (_, _) => close();
        await browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(TopLevelScripts.Close(PostFunction));
        browser.CoreWebView2.Navigate(url);
    }

    public async Task<string> GetTokenMessageAsync(AccessTokenRequest request, CancellationToken cancellationToken)
    {
        var keeper = await GetKeeperAsync();
        var controller = await CreateControllerAsync(keeper.CoreWebView2.Environment);
        try
        {
            var response = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var browser = controller.CoreWebView2;
            browser.Settings.AreHostObjectsAllowed = false;
            browser.NewWindowRequested += (_, e) => e.Handled = true;
            browser.ProcessFailed += (_, _) => response.TrySetException(new InvalidOperationException("The browser was closed."));
            browser.WebMessageReceived += (_, e) =>
            {
                var message = e.TryGetWebMessageAsString();
                if (TopLevelScripts.IsFromService(request.Url, e.Source) && request.IsResponse(message)) response.TrySetResult(message);
            };
            await browser.AddScriptToExecuteOnDocumentCreatedAsync(TopLevelScripts.Token(PostFunction, options.Origin));
            browser.Navigate(request.Url);
            return await response.Task.WaitAsync(cancellationToken);
        }
        finally
        {
            controller.Close();
        }
    }

    public async Task UpdateCookiesAsync()
    {
        var cookies = await (await GetKeeperAsync()).CoreWebView2.CookieManager.GetCookiesAsync(string.Empty);
        _cookies.Cookies.Update(cookies.Select(x => new Cookie(x.Name, x.Value, x.Path, x.Domain)
        {
            Secure = x.IsSecure, HttpOnly = x.IsHttpOnly, Expires = x.IsSession ? DateTime.MinValue : DateTime.UnixEpoch.AddSeconds(x.Expires)
        }));
    }

    public async Task ClearCookiesAsync()
    {
        (await GetKeeperAsync()).CoreWebView2.CookieManager.DeleteAllCookies();
        _cookies.Cookies.Clear();
    }

    public void Dispose()
    {
        _disposed = true;
        if (_keeper is { IsCompletedSuccessfully: true }) _keeper.Result.Close();
        _keeper = null;
    }

    private async Task<CoreWebView2Controller> GetKeeperAsync()
    {
        // Not started again for every image: they all wait for the same task.
        if (_keeper is null or { IsFaulted: true }) _keeper = StartAsync();

        var keeper = await _keeper;
        if (!_disposed) return keeper;

        keeper.Close();
        throw new ObjectDisposedException(nameof(WebViewAuthenticationHost));
    }

    private async Task<CoreWebView2Controller> StartAsync()
    {
        var environment = await CoreWebView2Environment.CreateWithOptionsAsync(string.Empty, options.UserDataFolder, new CoreWebView2EnvironmentOptions());
        var keeper = await CreateControllerAsync(environment);
        // After a crash, the next request starts the browser again.
        keeper.CoreWebView2.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) _keeper = null;
        };
        return keeper;
    }

    private static async Task<CoreWebView2Controller> CreateControllerAsync(CoreWebView2Environment environment)
    {
        return await environment.CreateCoreWebView2ControllerAsync(CoreWebView2ControllerWindowReference.CreateFromWindowHandle(MessageOnlyWindow));
    }
}
