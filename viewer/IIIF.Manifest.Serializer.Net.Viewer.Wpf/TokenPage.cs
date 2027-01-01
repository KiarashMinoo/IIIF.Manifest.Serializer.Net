using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace IIIF.Manifests.Serializer.Viewer.Wpf;

/// <summary>
///     An invisible page with the origin of the application, as if this were a viewer on the web. It opens the sign-in
///     windows, and receives tokens from hidden frames. As long as it exists, so does the browser with its session
///     cookies. Use it from the UI thread.
/// </summary>
internal sealed class TokenPage : IDisposable
{
    // Windows takes this as the parent of windows that are never shown.
    private static readonly IntPtr MessageOnlyWindow = new(-3);

    // The sandbox keeps the frame from navigating this page away or opening windows. Forms are for logins that forward the user by themselves.
    private const string Html = """
                                <!DOCTYPE html>
                                <title>IIIF Viewer</title>
                                <body>
                                <script>
                                const frames = new Map();
                                function requestToken(id, url) {
                                    const frame = document.createElement('iframe');
                                    frame.sandbox = 'allow-scripts allow-same-origin allow-forms';
                                    frame.style.display = 'none';
                                    frame.src = url;
                                    frames.set(id, frame);
                                    document.body.append(frame);
                                }
                                function endRequest(id) {
                                    frames.get(id)?.remove();
                                    frames.delete(id);
                                }
                                addEventListener('message', event => {
                                    for (const [id, frame] of frames)
                                        if (event.source === frame.contentWindow && event.origin === new URL(frame.src).origin)
                                            chrome.webview.postMessage({ id, message: JSON.stringify(event.data) ?? '' });
                                });
                                </script>
                                """;

    private readonly CoreWebView2Controller _controller;
    private readonly string _url;
    // The window that takes the next page this one opens.
    private SignInWindow? _nextWindow;

    private readonly Dictionary<string, (AccessTokenRequest Request, TaskCompletionSource<string> Response)> _requests = [];

    private TokenPage(CoreWebView2Controller controller, string origin)
    {
        _controller = controller;
        _url = origin + "/";
        Browser.AddWebResourceRequestedFilter(_url + "*", CoreWebView2WebResourceContext.Document);
        Browser.WebResourceRequested += OnWebResourceRequested;
        Browser.WebMessageReceived += OnWebMessageReceived;
        // The windows that are opened from here know their opener, and could send it elsewhere.
        Browser.NavigationStarting += (_, e) => e.Cancel = e.Uri != _url;
        Browser.NewWindowRequested += OnNewWindowRequested;
        Browser.ProcessFailed += (_, _) => Fail();
    }

    /// <summary>Whether the browser has crashed, so that a new page is needed.</summary>
    public bool HasFailed { get; private set; }

    private CoreWebView2 Browser => _controller.CoreWebView2;

    public static async Task<TokenPage> CreateAsync(string userDataFolder, string origin)
    {
        var environment = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
        var controller = await environment.CreateCoreWebView2ControllerAsync(MessageOnlyWindow);
        var page = new TokenPage(controller, origin);
        try
        {
            await page.LoadAsync();
            return page;
        }
        catch
        {
            page.Dispose();
            throw;
        }
    }

    /// <summary>Shows a page in a window and completes when that is closed.</summary>
    public async Task OpenWindowAsync(string url, Window? owner, CancellationToken cancellationToken)
    {
        var window = new SignInWindow { Owner = owner };
        await window.ShowAsync(Browser.Environment, url, async () =>
        {
            // Browsers only let a page close its window after several navigations, as with single sign-on, if a script has opened it.
            _nextWindow = window;
            await Browser.ExecuteScriptAsync($"void open({JsonSerializer.Serialize(url)})");
        }, cancellationToken);
    }

    /// <summary>Loads the token service in a hidden frame and returns its answer.</summary>
    public async Task<string> GetTokenMessageAsync(AccessTokenRequest request, CancellationToken cancellationToken)
    {
        var id = JsonSerializer.Serialize(request.MessageId);
        var response = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _requests.Add(request.MessageId, (request, response));
        try
        {
            await Browser.ExecuteScriptAsync($"requestToken({id}, {JsonSerializer.Serialize(request.Url)})");
            return await response.Task.WaitAsync(cancellationToken);
        }
        finally
        {
            _requests.Remove(request.MessageId);
            if (!HasFailed) _ = Browser.ExecuteScriptAsync($"endRequest({id})");
        }
    }

    public async Task CopyCookiesAsync(BrowserCookies target)
    {
        target.Update((await Browser.CookieManager.GetCookiesAsync(string.Empty)).Select(Convert).OfType<Cookie>());
    }

    public void DeleteCookies()
    {
        Browser.CookieManager.DeleteAllCookies();
    }

    public void Dispose()
    {
        Fail();
        _controller.Close();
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

    private void Fail()
    {
        HasFailed = true;
        foreach (var (_, response) in _requests.Values) response.TrySetException(new InvalidOperationException("The browser was closed."));
    }

    private async Task LoadAsync()
    {
        var loaded = new TaskCompletionSource<bool>();
        Browser.NavigationCompleted += (_, e) => loaded.TrySetResult(e.IsSuccess);
        Browser.Navigate(_url);
        if (!await loaded.Task) throw new InvalidOperationException($"The page for '{_url}' couldn't be loaded.");
    }

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        e.Response = Browser.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(Html)), 200, "OK", "Content-Type: text/html; charset=utf-8");
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.NewWindow = _nextWindow?.Browser;
        e.Handled = true;
        _nextWindow = null;
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        var json = JsonSerializer.Deserialize<JsonElement>(e.WebMessageAsJson);
        var id = json.GetProperty("id").GetString()!;
        var message = json.GetProperty("message").GetString()!;
        if (_requests.TryGetValue(id, out var pending) && pending.Request.IsResponse(message)) pending.Response.TrySetResult(message);
    }
}
