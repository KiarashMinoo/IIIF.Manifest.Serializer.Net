using Android.Content;
using Android.OS;
using Android.Webkit;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using AndroidWebView = Android.Webkit.WebView;
using WebView = Microsoft.Maui.Controls.WebView;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     Android's WebView. An invisible page with the origin of the application, as if this were a viewer on the web, opens
///     the sign-in page and receives tokens from hidden frames.
/// </summary>
internal sealed class PlatformBrowser(WebViewAuthenticationOptions options) : IPlatformBrowser
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    // The sandbox keeps the frame from navigating this page away or opening windows. Forms are for logins that forward the user by themselves.
    private const string Html = """
                                <!DOCTYPE html>
                                <title>IIIF Viewer</title>
                                <body>
                                <script>
                                const requests = new Map();
                                function requestToken(id, url) {
                                    const frame = document.createElement('iframe');
                                    frame.sandbox = 'allow-scripts allow-same-origin allow-forms';
                                    frame.style.display = 'none';
                                    frame.src = url;
                                    requests.set(id, { frame, messages: [] });
                                    document.body.append(frame);
                                }
                                function takeMessages(id) {
                                    return requests.get(id)?.messages.splice(0) ?? [];
                                }
                                function endRequest(id) {
                                    requests.get(id)?.frame.remove();
                                    requests.delete(id);
                                }
                                addEventListener('message', event => {
                                    for (const { frame, messages } of requests.values())
                                        if (event.source === frame.contentWindow && event.origin === new URL(frame.src).origin)
                                            messages.push(JSON.stringify(event.data) ?? '');
                                });
                                </script>
                                """;

    private readonly CookieJar _cookies = new();
    private Task<Opener>? _opener;

    public ICookieJar Cookies => _cookies;

    public async Task OpenAsync(WebView view, string url, Action close)
    {
        var opener = await GetOpenerAsync();
        var handler = (IWebViewHandler)(view.Handler ?? throw new InvalidOperationException("The sign-in page isn't on screen."));
        var browser = handler.PlatformView;
        browser.Settings.SetSupportMultipleWindows(false); // further windows open in the same view
        browser.SetWebChromeClient(new ClosingChromeClient(handler, close));
        CookieManager.Instance!.SetAcceptThirdPartyCookies(browser, true); // logins can use frames as well

        // Browsers only let a page close its window after several navigations, as with single sign-on, if a script has opened it.
        opener.Client.NextWindow = browser;
        opener.View.EvaluateJavascript($"void open({JavaScript.Quote(url)})", null);
    }

    public async Task<string> GetTokenMessageAsync(AccessTokenRequest request, CancellationToken cancellationToken)
    {
        var view = (await GetOpenerAsync()).View;
        var id = JavaScript.Quote(request.MessageId);
        view.EvaluateJavascript($"requestToken({id}, {JavaScript.Quote(request.Url)})", null);
        try
        {
            // An object that scripts can call would be visible to the frame, too. Asking the page avoids that.
            while (true)
            {
                await Task.Delay(PollInterval, cancellationToken);
                var messages = JavaScript.ReadStrings(await EvaluateAsync(view, $"takeMessages({id})"));
                if (messages.FirstOrDefault(request.IsResponse) is { } message) return message;
            }
        }
        finally
        {
            view.EvaluateJavascript($"endRequest({id})", null);
        }
    }

    public Task UpdateCookiesAsync()
    {
        CookieManager.Instance!.Flush(); // keeps users signed in if the system ends the application
        return Task.CompletedTask;
    }

    public Task ClearCookiesAsync()
    {
        var cleared = new TaskCompletionSource();
        CookieManager.Instance!.RemoveAllCookies(new ValueCallback(_ => cleared.TrySetResult()));
        return cleared.Task;
    }

    public void Dispose()
    {
        if (_opener is { IsCompletedSuccessfully: true }) _opener.Result.View.Destroy();
        _opener = null;
    }

    private async Task<Opener> GetOpenerAsync()
    {
        if (_opener is null or { IsFaulted: true }) _opener = CreateOpenerAsync();
        return await _opener;
    }

    private async Task<Opener> CreateOpenerAsync()
    {
        var loaded = new TaskCompletionSource();
        var view = new AndroidWebView(Android.App.Application.Context);
        var client = new OpeningChromeClient();
        view.Settings.JavaScriptEnabled = true;
        view.Settings.JavaScriptCanOpenWindowsAutomatically = true;
        view.Settings.SetSupportMultipleWindows(true);
        view.SetWebChromeClient(client);
        view.SetWebViewClient(new LoadingClient(loaded));
        CookieManager.Instance!.SetAcceptThirdPartyCookies(view, true); // the token service is in a frame
        view.LoadDataWithBaseURL(options.Origin + "/", Html, "text/html", "utf-8", null);
        await loaded.Task;
        return new Opener(view, client);
    }

    private static Task<string> EvaluateAsync(AndroidWebView view, string script)
    {
        var result = new TaskCompletionSource<string>();
        view.EvaluateJavascript(script, new ValueCallback(x => result.TrySetResult(x?.ToString() ?? "null")));
        return result.Task;
    }

    private sealed record Opener(AndroidWebView View, OpeningChromeClient Client);

    /// <summary>Asks the browser for each request, since it doesn't tell which addresses a cookie is for.</summary>
    private sealed class CookieJar : ICookieJar
    {
        public string GetHeader(Uri url)
        {
            return CookieManager.Instance?.GetCookie(url.AbsoluteUri) ?? string.Empty;
        }

        public void Store(Uri url, string header)
        {
            CookieManager.Instance?.SetCookie(url.AbsoluteUri, header);
        }
    }

    private sealed class OpeningChromeClient : WebChromeClient
    {
        public AndroidWebView? NextWindow { get; set; }

        public override bool OnCreateWindow(AndroidWebView? view, bool isDialog, bool isUserGesture, Message? resultMsg)
        {
            if (NextWindow is null || resultMsg?.Obj is not AndroidWebView.WebViewTransport transport) return false;

            transport.WebView = NextWindow;
            NextWindow = null;
            resultMsg.SendToTarget();
            return true;
        }
    }

    // Based on that of MAUI, which lets users choose files.
    private sealed class ClosingChromeClient(IWebViewHandler handler, Action close) : MauiWebChromeClient(handler)
    {
        public override void OnCloseWindow(AndroidWebView? window)
        {
            close();
        }
    }

    private sealed class LoadingClient(TaskCompletionSource loaded) : WebViewClient
    {
        public override void OnPageFinished(AndroidWebView? view, string? url)
        {
            loaded.TrySetResult();
        }
    }

    private sealed class ValueCallback(Action<Java.Lang.Object?> onValue) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value)
        {
            onValue(value);
        }
    }
}
