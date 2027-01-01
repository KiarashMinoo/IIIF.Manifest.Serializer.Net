using System.Net;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using WebKit;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     WKWebView, with the data store that all web views of the application share.
/// </summary>
internal sealed class PlatformBrowser(WebViewAuthenticationOptions options) : IPlatformBrowser
{
    private const string HandlerName = "iiifViewer";
    private const string PostFunction = $"webkit.messageHandlers.{HandlerName}.postMessage.bind(webkit.messageHandlers.{HandlerName})";

    private readonly ContainerCookieJar _cookies = new();

    public ICookieJar Cookies => _cookies;

    private static WKHttpCookieStore Store => WKWebsiteDataStore.DefaultDataStore.HttpCookieStore;

    public Task OpenAsync(WebView view, string url, Action close)
    {
        var handler = (IWebViewHandler)(view.Handler ?? throw new InvalidOperationException("The sign-in page isn't on screen."));
        var browser = handler.PlatformView;
        // The view doesn't keep its delegate alive, so the page does.
        view.BindingContext = browser.UIDelegate = new SameViewDelegate(handler);
        AddScript(browser.Configuration.UserContentController, TopLevelScripts.Close($"({PostFunction})"), (_, _) => close());
        browser.LoadRequest(new NSUrlRequest(new NSUrl(url)));
        return Task.CompletedTask;
    }

    public async Task<string> GetTokenMessageAsync(AccessTokenRequest request, CancellationToken cancellationToken)
    {
        var response = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var configuration = new WKWebViewConfiguration();
        AddScript(configuration.UserContentController, TopLevelScripts.Token($"({PostFunction})", options.Origin), (message, page) =>
        {
            if (TopLevelScripts.IsFromService(request.Url, page) && request.IsResponse(message)) response.TrySetResult(message);
        });
        using var browser = new WKWebView(CGRect.Empty, configuration);
        try
        {
            browser.LoadRequest(new NSUrlRequest(new NSUrl(request.Url)));
            return await response.Task.WaitAsync(cancellationToken);
        }
        finally
        {
            browser.StopLoading();
            // It would keep the handler alive, and the handler this method.
            configuration.UserContentController.RemoveScriptMessageHandler(HandlerName);
        }
    }

    public async Task UpdateCookiesAsync()
    {
        _cookies.Cookies.Update((await Store.GetAllCookiesAsync()).Select(x => new Cookie(x.Name, x.Value, x.Path, x.Domain)
        {
            Secure = x.IsSecure, HttpOnly = x.IsHttpOnly, Expires = x.ExpiresDate is null ? DateTime.MinValue : ((DateTime)x.ExpiresDate).ToUniversalTime()
        }));
    }

    public async Task ClearCookiesAsync()
    {
        foreach (var cookie in await Store.GetAllCookiesAsync()) await Store.DeleteCookieAsync(cookie);
        _cookies.Cookies.Clear();
    }

    public void Dispose()
    {
    }

    private static void AddScript(WKUserContentController controller, string script, Action<string, string?> onMessage)
    {
        controller.AddUserScript(new WKUserScript(new NSString(script), WKUserScriptInjectionTime.AtDocumentStart, true));
        controller.AddScriptMessageHandler(new MessageHandler(onMessage), HandlerName);
    }

    private sealed class MessageHandler(Action<string, string?> onMessage) : NSObject, IWKScriptMessageHandler
    {
        public void DidReceiveScriptMessage(WKUserContentController userContentController, WKScriptMessage message)
        {
            onMessage(message.Body.ToString(), message.FrameInfo.Request.Url?.AbsoluteString);
        }
    }

    // Logins can open further windows. WebKit drops them unless the application shows them somewhere.
    private sealed class SameViewDelegate(IWebViewHandler handler) : MauiWebViewUIDelegate(handler)
    {
        public override WKWebView? CreateWebView(WKWebView webView, WKWebViewConfiguration configuration, WKNavigationAction navigationAction, WKWindowFeatures windowFeatures)
        {
            webView.LoadRequest(navigationAction.Request);
            return null;
        }
    }
}
