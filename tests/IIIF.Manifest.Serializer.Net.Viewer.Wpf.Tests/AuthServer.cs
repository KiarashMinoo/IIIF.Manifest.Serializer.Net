using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Viewer.Wpf.Tests;

/// <summary>
///     An institution on this computer, with a restricted image, a login, and token services for Auth 1.0 and 2.0. The
///     login takes several pages, as with single sign-on, and then closes its window by script.
/// </summary>
internal sealed class AuthServer : IDisposable
{
    private readonly HttpListener _listener = new();

    // A session has two cookies: servers need SameSite=None for the token frame, which browsers only accept with Secure.
    private const string Session = "session=member";

    public AuthServer()
    {
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            Url = $"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}";
        }

        _listener.Prefixes.Add(Url + "/");
        _listener.Start();
        _ = ServeAsync();
    }

    public string Url { get; }

    /// <summary>When false, the login page waits for a user who never comes.</summary>
    public bool LogsInByItself { get; set; } = true;

    public ConcurrentQueue<string> Requests { get; } = [];

    public string CreateManifest(bool isAuth1)
    {
        var service = isAuth1
            ? ""
            : $$"""
                , "service": [{ "id": "{{Url}}/probe", "type": "AuthProbeService2", "service": [{
                    "id": "{{Url}}/login", "type": "AuthAccessService2", "profile": "active",
                    "label": { "en": ["Example Library"] }, "heading": { "en": ["Please log in"] }, "note": { "en": ["Members only"] }, "confirmLabel": { "en": ["Log in"] },
                    "service": [{ "id": "{{Url}}/token", "type": "AuthAccessTokenService2" }, { "id": "{{Url}}/logout", "type": "AuthLogoutService2", "label": { "en": ["Log out"] } }] }] }]
                """;
        return $$"""
                 {
                   "@context": "http://iiif.io/api/presentation/3/context.json", "id": "{{Url}}/manifest", "type": "Manifest", "label": { "en": ["Restricted"] },
                   "items": [{ "id": "{{Url}}/canvas", "type": "Canvas", "width": 1000, "height": 1000, "items": [{ "id": "{{Url}}/page", "type": "AnnotationPage", "items": [{
                     "id": "{{Url}}/annotation", "type": "Annotation", "motivation": "painting", "target": "{{Url}}/canvas",
                     "body": { "id": "{{Url}}/image/full/max/0/default.jpg", "type": "Image", "format": "image/jpeg", "width": 1000, "height": 1000,
                       "service": [{ "id": "{{Url}}/image", "type": "ImageService3", "profile": "level2" {{service}} }] } }] }] }]
                 }
                 """;
    }

    public void Dispose()
    {
        _listener.Close();
    }

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            try
            {
                var context = await _listener.GetContextAsync();
                Respond(context);
                context.Response.Close();
            }
            catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                // The server was closed, or the browser has gone away.
            }
        }
    }

    private void Respond(HttpListenerContext context)
    {
        var (request, response) = (context.Request, context.Response);
        var cookies = request.Headers["Cookie"] ?? "";
        var hasFrameCookie = cookies.Contains($"frame-{Session}");
        var hasImageCookie = cookies.Contains($"image-{Session}");
        Requests.Enqueue($"{request.HttpMethod} {request.Url!.AbsolutePath}");

        switch (request.Url.AbsolutePath)
        {
            case "/login" when request.HttpMethod == "GET":
                var submit = LogsInByItself ? "<script>document.forms[0].submit()</script>" : "";
                Html($"<title>Example Library</title><form method='post' action='/login'><button>Log in</button></form>{submit}");
                break;
            case "/login":
                response.Headers.Add("Set-Cookie", $"frame-{Session}; Path=/; HttpOnly; Secure; SameSite=None");
                response.Headers.Add("Set-Cookie", $"image-{Session}; Path=/; HttpOnly");
                Redirect("/welcome");
                break;
            case "/welcome":
                Html("<script>setTimeout(() => location = '/done', 50)</script>");
                break;
            case "/done":
                Html("<script>window.close()</script>");
                break;
            case "/logout":
                response.Headers.Add("Set-Cookie", "frame-session=; Path=/; HttpOnly; Secure; SameSite=None; Max-Age=0");
                response.Headers.Add("Set-Cookie", "image-session=; Path=/; HttpOnly; Max-Age=0");
                Html("<script>window.close()</script>");
                break;

            case "/token":
                var id = request.QueryString["messageId"];
                var origin = request.QueryString["origin"];
                if (hasFrameCookie)
                    Html($$"""
                           <script>
                           parent.postMessage({ messageId: 'other', accessToken: 'wrong' }, '{{origin}}');
                           parent.postMessage({ '@context': 'http://iiif.io/api/auth/2/context.json', type: 'AuthAccessToken2', messageId: '{{id}}', accessToken: 'secret', expiresIn: 3600 }, '{{origin}}');
                           </script>
                           """);
                else
                    Html($$"""
                           <script>parent.postMessage({ type: 'AuthAccessTokenError2', profile: 'missingAspect', messageId: '{{id}}', heading: { en: ['Not logged in'] } }, '{{origin}}')</script>
                           """);
                break;
            case "/token1":
                Json(hasImageCookie ? """{ "accessToken": "secret", "expiresIn": 3600 }""" : """{ "error": "missingCredentials", "description": "Not logged in" }""", hasImageCookie ? 200 : 401);
                break;
            case "/probe":
                Json($$"""{ "@context": "http://iiif.io/api/auth/2/context.json", "type": "AuthProbeResult2", "status": {{(HasToken() ? 200 : 401)}} }""");
                break;

            case "/image/info.json":
                // Auth 1.0 images name their services here. With 2.0, the manifest has them.
                var isAuth1 = request.QueryString.Count == 0 && IsAuth1;
                var services = isAuth1
                    ? $$"""
                        , "service": [{ "@context": "http://iiif.io/api/auth/1/context.json", "@id": "{{Url}}/login", "profile": "http://iiif.io/api/auth/1/login", "label": "Example Library",
                          "service": [{ "@id": "{{Url}}/token1", "profile": "http://iiif.io/api/auth/1/token" }] }]
                        """
                    : "";
                Json($$"""
                       { "@context": "http://iiif.io/api/image/3/context.json", "id": "{{Url}}/image", "type": "ImageService3", "protocol": "http://iiif.io/api/image",
                         "profile": "level2", "width": 1000, "height": 1000, "tiles": [{ "width": 500, "scaleFactors": [1, 2] }] {{services}} }
                       """, isAuth1 && !HasToken() ? 401 : 200);
                break;
            case var path when path.StartsWith("/image/"):
                if (hasImageCookie) Write(FakeImages.Encode(SKColors.Lime), "image/png");
                else response.StatusCode = 401;
                break;
            default:
                response.StatusCode = 404;
                break;
        }

        return;

        bool HasToken() => request.Headers["Authorization"] == "Bearer secret";

        void Html(string html) => Write(Encoding.UTF8.GetBytes("<!DOCTYPE html>" + html), "text/html; charset=utf-8");

        void Json(string json, int status = 200)
        {
            response.StatusCode = status;
            Write(Encoding.UTF8.GetBytes(json), "application/json");
        }

        void Write(byte[] content, string type)
        {
            response.ContentType = type;
            response.OutputStream.Write(content);
        }

        void Redirect(string url)
        {
            response.StatusCode = 302;
            response.Headers["Location"] = url;
        }
    }

    public bool IsAuth1 { get; set; }

    public int Count(string request)
    {
        return Requests.Count(x => x == request);
    }
}
