using System.Net;
using System.Net.Http;
using IIIF.Manifests.Serializer.Viewer.Skia;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     How an <see cref="IiifManifestViewer" /> loads images, and whether the user can sign in to see restricted ones.
///     One connection can serve several viewers, and usually lives as long as the application. Dispose it after the
///     viewers that use it are closed.
/// </summary>
public sealed class ViewerConnection : IDisposable
{
    private static readonly Lazy<ViewerConnection> LazyDefault = new(() => FromHttpClient(CreateHttpClient(CreateHandler())));

    private readonly IDisposable[] _owned;

    /// <summary>Combines parts that the caller has set up, and still owns.</summary>
    /// <param name="imageLoader">Finds the images of a canvas.</param>
    /// <param name="dataProvider">Fetches tiles.</param>
    /// <param name="authenticator">
    ///     The authenticator that <paramref name="imageLoader" /> was created with, or null if there is none.
    /// </param>
    public ViewerConnection(CanvasImageLoader imageLoader, IImageDataProvider dataProvider, ContentAuthenticator? authenticator = null)
        : this(imageLoader, dataProvider, authenticator, [])
    {
    }

    private ViewerConnection(CanvasImageLoader imageLoader, IImageDataProvider dataProvider, ContentAuthenticator? authenticator, IDisposable[] owned)
    {
        ImageLoader = imageLoader ?? throw new ArgumentNullException(nameof(imageLoader));
        DataProvider = dataProvider ?? throw new ArgumentNullException(nameof(dataProvider));
        Authenticator = authenticator;
        _owned = owned;
    }

    /// <summary>Finds the images of a canvas.</summary>
    public CanvasImageLoader ImageLoader { get; }

    /// <summary>Fetches tiles.</summary>
    public IImageDataProvider DataProvider { get; }

    /// <summary>
    ///     Knows the user's sessions, e.g. for a sign-out button, and loads restricted manifests; null if signing in
    ///     isn't supported.
    /// </summary>
    public ContentAuthenticator? Authenticator { get; }

    /// <summary>
    ///     The browser that <see cref="CreateWithSignIn" /> has set up, e.g. to clear its cookies when another person takes
    ///     over the device; otherwise null.
    /// </summary>
    public WebViewAuthenticationHost? AuthenticationHost { get; private init; }

    /// <summary>Used by viewers without a connection of their own. Doesn't support signing in.</summary>
    internal static ViewerConnection Default => LazyDefault.Value;

    /// <summary>
    ///     Creates a connection that doesn't support signing in. Restricted images fail to load like any other failed
    ///     request.
    /// </summary>
    /// <param name="httpClient">Loads everything. The caller owns it.</param>
    public static ViewerConnection FromHttpClient(HttpClient httpClient)
    {
        var retry = new BusyServerRetry();
        return new ViewerConnection(new CanvasImageLoader(new TileSourceResolver(new HttpImageInfoProvider(httpClient, retry))), new HttpImageDataProvider(httpClient, retry));
    }

    /// <summary>
    ///     Creates a connection that lets the user sign in with IIIF Auth 1.0 and 2.0, on a page with the
    ///     browser of the platform. Call this on the UI thread.
    /// </summary>
    /// <param name="browserOptions">Settings of the browser.</param>
    /// <param name="authenticationOptions">
    ///     Settings for signing in. <see cref="AuthenticationOptions.Origin" /> is ignored in favor of
    ///     <see cref="WebViewAuthenticationOptions.Origin" />, since the two must agree.
    /// </param>
    public static ViewerConnection CreateWithSignIn(WebViewAuthenticationOptions? browserOptions = null, AuthenticationOptions? authenticationOptions = null)
    {
        var host = new WebViewAuthenticationHost(browserOptions);
        var handler = host.CreateHandler();
        var client = CreateHttpClient(handler);
        var retry = new BusyServerRetry();
        var authenticator = new ContentAuthenticator(client, host, (authenticationOptions ?? new AuthenticationOptions()) with { Origin = host.Origin }, retry);
        var imageClient = CreateHttpClient(new AccessTokenHandler(authenticator, handler));

        return new ViewerConnection(new CanvasImageLoader(authenticator), new HttpImageDataProvider(imageClient, retry), authenticator, [imageClient, client, authenticator, host])
        {
            AuthenticationHost = host
        };
    }

    /// <summary>Releases what this class has created itself, including the browser. Call this on the UI thread.</summary>
    public void Dispose()
    {
        foreach (var item in _owned) item.Dispose();
    }

    // The same handler on all platforms. Those of Android and iOS differ in how they treat cookies and redirects.
    internal static SocketsHttpHandler CreateHandler()
    {
        return new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            MaxConnectionsPerServer = 8, // a long scroll can ask for many documents at once
            PooledConnectionLifetime = TimeSpan.FromMinutes(5) // picks up DNS changes
        };
    }

    internal static HttpClient CreateHttpClient(HttpMessageHandler handler)
    {
        var client = new HttpClient(handler);
        // Some servers refuse requests that don't name a client.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("IIIF.Manifest.Serializer.Net.Viewer.Maui");
        return client;
    }
}
