using System.Net;
using System.Net.Http;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Properties.Services.Auth2;
using IIIF.Manifests.Serializer.Properties.Services.Auth2.Responses;
using IIIF.Manifests.Serializer.Shared.Service;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Finds out whether the user may see restricted resources, and lets them sign in. Supports Auth 1.0 and 2.0. What
///     works without the user (existing sessions, and the <c>external</c> and <c>kiosk</c> patterns) happens by itself;
///     for the rest, <see cref="ContentAccess.Prompts" /> says what to offer.
/// </summary>
/// <remarks>
///     All members are thread-safe. Pass the instance to <see cref="CanvasImageLoader" /> and, for Auth 1.0 servers that
///     expect the token with every image request, to <see cref="AccessTokenHandler" />.
/// </remarks>
public sealed class ContentAuthenticator : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly IAuthenticationHost _host;
    private readonly AuthenticationOptions _options;
    private readonly AccessTokenStore _tokens;
    private readonly BusyServerRetry _retry;

    // Which Auth 1.0 services protect a resource, by resource key.
    private readonly Dictionary<string, IReadOnlyList<AccessService>> _servicesByResource = [];
    private int _version;

    /// <summary>Creates an authenticator without any sessions.</summary>
    /// <param name="httpClient">
    ///     Requests probe services and documents. It must share its cookies with <paramref name="host" />. The caller
    ///     owns it.
    /// </param>
    /// <param name="host">Opens the browser windows.</param>
    /// <param name="options">Settings, of which <see cref="AuthenticationOptions.Origin" /> is required.</param>
    /// <param name="retry">
    ///     Waits for busy servers; share it with the other parts that load from them. By default, a new one that waits up
    ///     to 5 times.
    /// </param>
    public ContentAuthenticator(HttpClient httpClient, IAuthenticationHost host, AuthenticationOptions options, BusyServerRetry? retry = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        if (options is null) throw new ArgumentNullException(nameof(options));
        if (string.IsNullOrWhiteSpace(options.Origin)) throw new ArgumentException("Origin is required.", nameof(options));
        if (options.TokenTimeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options), "TokenTimeout must be positive.");

        _options = options with { Origin = options.Origin.TrimEnd('/') };
        _tokens = new AccessTokenStore(host, _options);
        _retry = retry ?? new BusyServerRetry();
    }

    /// <summary>
    ///     Raised after signing in or out and by <see cref="Refresh" />, when the images should be loaded again. Can be
    ///     raised on a background thread.
    /// </summary>
    public event EventHandler? AccessChanged;

    /// <summary>The services that currently grant access.</summary>
    public IReadOnlyList<AuthenticationSession> Sessions => _tokens.Sessions;

    /// <summary>Changes together with <see cref="AccessChanged" />, so that outdated results can be recognized.</summary>
    internal int Version => Volatile.Read(ref _version);

    /// <summary>
    ///     Checks a resource by the Auth services in its description, preferring 2.0. Without any, access counts as
    ///     granted.
    /// </summary>
    /// <param name="url">URL of the resource. With Auth 1.0 it is requested, since there is no probe service.</param>
    /// <param name="services">The <c>service</c> property of the resource.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <exception cref="HttpRequestException">A request failed for another reason than missing access.</exception>
    public async Task<ContentAccess> CheckAccessAsync(string url, IEnumerable<IBaseService> services, CancellationToken cancellationToken = default)
    {
        if (url is null) throw new ArgumentNullException(nameof(url));
        if (services is null) throw new ArgumentNullException(nameof(services));

        var known = services.ToList();
        var probes = known.OfType<AuthProbeService2>().ToList();
        if (probes.Count > 0) return await CheckProbesAsync(probes, cancellationToken).ConfigureAwait(false);
        if (!known.OfType<AuthService1>().Any()) return ContentAccess.Granted;

        return (await RequestAsync(url, known, false, cancellationToken).ConfigureAwait(false)).Access;
    }

    /// <summary>
    ///     Requests a JSON document that may be restricted: a manifest, a collection, or an <c>info.json</c>. The Auth
    ///     services are taken from the document itself, which servers also send when they deny access.
    /// </summary>
    /// <exception cref="HttpRequestException">The request failed for another reason than missing access.</exception>
    public Task<ProtectedDocument> GetDocumentAsync(string url, CancellationToken cancellationToken = default)
    {
        return GetDocumentAsync(url, [], cancellationToken);
    }

    /// <summary>
    ///     Opens the page of the access service, waits until it is closed, and requests a token. On success,
    ///     <see cref="AccessChanged" /> is raised.
    /// </summary>
    /// <param name="prompt">The option the user has chosen, from <see cref="ContentAccess.Prompts" />.</param>
    /// <param name="cancellationToken">Closes the window.</param>
    public async Task<SignInResult> SignInAsync(AccessPrompt prompt, CancellationToken cancellationToken = default)
    {
        if (prompt is null) throw new ArgumentNullException(nameof(prompt));

        var service = prompt.Service;
        var response = await _tokens.SignInAsync(service, cancellationToken).ConfigureAwait(false);
        if (response.Token is null)
        {
            var hasMessage = response.Heading.Count > 0 || response.Note.Count > 0;
            return new SignInResult(false, response.Error, hasMessage ? response.Heading : service.ErrorHeading, hasMessage ? response.Note : service.ErrorNote);
        }

        Refresh();
        return new SignInResult(true, null, [], []);
    }

    /// <summary>
    ///     Forgets the token and opens the logout page, if the service has one. Cookies in a container that belongs to
    ///     the application are left to the application.
    /// </summary>
    /// <param name="session">One of <see cref="Sessions" />.</param>
    /// <param name="cancellationToken">Closes the window. The token is forgotten regardless.</param>
    public async Task SignOutAsync(AuthenticationSession session, CancellationToken cancellationToken = default)
    {
        if (session is null) throw new ArgumentNullException(nameof(session));

        _tokens.Remove(session);
        try
        {
            if (session.Service.LogoutUrl is { } url) await _host.OpenWindowAsync(url, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Refresh();
        }
    }

    /// <summary>
    ///     Makes loaders check restricted images again, and raises <see cref="AccessChanged" />. Call this when tiles
    ///     that used to load are answered with 401, because the session on the server has ended, or to retry after
    ///     access was denied.
    /// </summary>
    public void Refresh()
    {
        _tokens.ForgetFailures();
        Interlocked.Increment(ref _version);
        AccessChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Releases internal resources. Sessions on the server stay open.</summary>
    public void Dispose()
    {
        _tokens.Dispose();
    }

    internal Task<ProtectedDocument> GetDocumentAsync(string url, IReadOnlyCollection<IBaseService> knownServices, CancellationToken cancellationToken)
    {
        if (url is null) throw new ArgumentNullException(nameof(url));

        return RequestAsync(url, knownServices, true, cancellationToken);
    }

    /// <summary>
    ///     Returns the Auth 1.0 token for a URL at or below a resource seen before, e.g. a tile; null if none applies.
    ///     Auth 2.0 tokens are only for probe services.
    /// </summary>
    internal async Task<string?> FindTokenAsync(Uri url, CancellationToken cancellationToken)
    {
        var services = FindServices(WebAddress.GetResourceKey(url.AbsoluteUri));
        foreach (var service in services.Where(x => _tokens.FindSession(x) is not null && CanSendToken(x, url)))
        {
            if (await _tokens.GetTokenAsync(service, [], cancellationToken).ConfigureAwait(false) is { } token) return token;
        }

        return null;
    }

    /// <summary>Repeats a request with every token that can be had without the user, until access is granted.</summary>
    /// <param name="current">The token for the first request, or null to start without one.</param>
    /// <param name="request">Sends the request, without a token if given null.</param>
    /// <param name="isGranted">Whether a reply grants full access.</param>
    /// <param name="isUsable">Whether a reply offers something to show, if only a lesser version.</param>
    /// <param name="getServices">Finds the services once the first reply is known, which can name them.</param>
    /// <param name="cancellationToken">Cancels waiting for tokens.</param>
    private async Task<TReply> AuthorizeAsync<TReply>(
        Credentials? current,
        Func<Credentials?, Task<TReply>> request,
        Func<TReply, bool> isGranted,
        Func<TReply, bool> isUsable,
        Func<TReply, IEnumerable<AccessService>> getServices,
        CancellationToken cancellationToken)
    {
        var first = await request(current).ConfigureAwait(false);
        if (isGranted(first)) return first;

        var latest = first;
        var rejected = new HashSet<string>();
        if (current is not null) rejected.Add(current.Token);

        foreach (var service in getServices(first))
        {
            // At most twice: with the token at hand, and with a renewed one.
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var token = await _tokens.GetTokenAsync(service, rejected, cancellationToken).ConfigureAwait(false);
                if (token is null || !rejected.Add(token)) break;

                latest = await request(new Credentials(service, token)).ConfigureAwait(false);
                if (isGranted(latest)) return latest;
            }
        }

        if (isUsable(latest)) return latest;

        // A rejected token can get less than none at all, e.g. an error instead of the version for the public.
        var anonymous = current is null ? first : await request(null).ConfigureAwait(false);
        return isUsable(anonymous) ? anonymous : latest;
    }

    private Credentials? FindCurrentToken(IEnumerable<AccessService> services)
    {
        return services
            .Select(x => _tokens.FindSession(x) is { IsExpired: false } session ? new Credentials(x, session.Token) : null)
            .FirstOrDefault(x => x is not null);
    }

    private static IReadOnlyList<AccessPrompt> CreatePrompts(IEnumerable<AccessService> services)
    {
        return services.Where(x => x.NeedsUser).Select(x => new AccessPrompt(x)).ToList().AsReadOnly();
    }

    // ---- Auth 2.0: a probe service tells what would happen to a request for the resource.

    private async Task<ContentAccess> CheckProbesAsync(IEnumerable<AuthProbeService2> probes, CancellationToken cancellationToken)
    {
        ContentAccess? denied = null;
        foreach (var probe in probes.Where(x => WebAddress.IsValid(x.Id)).GroupBy(x => x.Id).Select(x => x.First()))
        {
            var access = await CheckProbeAsync(probe, cancellationToken).ConfigureAwait(false);
            if (access.Status == AccessStatus.Granted) return access;

            denied = denied?.Merge(access) ?? access;
        }

        return denied ?? new ContentAccess { Status = AccessStatus.Denied };
    }

    private async Task<ContentAccess> CheckProbeAsync(AuthProbeService2 probe, CancellationToken cancellationToken)
    {
        var services = AccessService.FromAuth2(probe);
        var result = await AuthorizeAsync(FindCurrentToken(services), x => ProbeAsync(probe.Id, x?.Token, cancellationToken),
            IsGranted, x => IsGranted(x) || x.Substitute.Count > 0, _ => services, cancellationToken).ConfigureAwait(false);
        if (IsGranted(result)) return ContentAccess.Granted with { Location = result.Location };

        var hasMessage = result.Heading.Count > 0 || result.Note.Count > 0;
        var substitutes = result.Substitute.Where(x => WebAddress.IsValid(x?.Id)).ToList();
        return new ContentAccess
        {
            Status = substitutes.Count > 0 ? AccessStatus.Reduced : AccessStatus.Denied,
            Prompts = CreatePrompts(services),
            Heading = hasMessage ? result.Heading : probe.ErrorHeading,
            Note = hasMessage ? result.Note : probe.ErrorNote,
            Substitutes = substitutes.AsReadOnly()
        };
    }

    private static bool IsGranted(AuthProbeResult2 result)
    {
        return result.Status is >= 200 and < 300 || (result.Status is >= 300 and < 400 && WebAddress.IsValid(result.Location?.Id));
    }

    private async Task<AuthProbeResult2> ProbeAsync(string url, string? token, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(url, token, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
        var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (LenientJson.TryRead<AuthProbeResult2>(json) is { Status: > 0 } result) return result;

        // The status belongs in the body, but this answer is clear enough.
        if (IsDenied(response)) return new AuthProbeResult2((int)response.StatusCode);

        response.EnsureSuccessStatusCode();
        throw new HttpRequestException($"The response from probe service '{url}' isn't a valid probe result.");
    }

    // ---- Auth 1.0: the document that describes the content is restricted in the same way as the content.

    private async Task<ProtectedDocument> RequestAsync(string url, IReadOnlyCollection<IBaseService> knownServices, bool isDocument, CancellationToken cancellationToken)
    {
        var known = AccessService.FromAuth1(knownServices);
        if (known.Count == 0) known = FindServices(WebAddress.GetResourceKey(url));


        var services = known;
        List<AuthProbeService2> probes = [];
        var reply = await AuthorizeAsync(FindCurrentToken(known), x => RequestAsync(url, x, isDocument, cancellationToken),
            IsFullVersion, x => x.IsSuccess, _ => probes.Count > 0 ? [] : services, cancellationToken).ConfigureAwait(false);

        if (probes.Count > 0)
        {
            var probed = await CheckProbesAsync(probes, cancellationToken).ConfigureAwait(false);
            // The document itself needn't be restricted, and is sent along with a 401 as well.
            return new ProtectedDocument(probed.Status == AccessStatus.Granted ? reply.Content : null, probed) { IsProtected = true };
        }

        Register(url, services);
        if (reply.Description?.Id is { } id) Register(id, services);

        if (IsFullVersion(reply)) return new ProtectedDocument(reply.Content, ContentAccess.Granted) { IsProtected = services.Count > 0 };

        // The messages are about a failed attempt, so they don't fit before there was one.
        var failed = services.FirstOrDefault(x => _tokens.FindSession(x) is not null);
        return new ProtectedDocument(reply.IsSuccess ? reply.Content : null, new ContentAccess
        {
            Status = reply.IsSuccess ? AccessStatus.Reduced : AccessStatus.Denied,
            Prompts = CreatePrompts(services),
            Heading = failed?.ErrorHeading ?? [],
            Note = failed?.ErrorNote ?? []
        }) { IsProtected = true };

        // Also picks up the services, which are often only named in the reply.
        bool IsFullVersion(DocumentReply x)
        {
            if (x.Description is { } description)
            {
                if (description.Service.OfType<AuthProbeService2>().ToList() is { Count: > 0 } found) probes = found;
                if (AccessService.FromAuth1(description.Service) is { Count: > 0 } named) services = named;
            }

            // Instead of denying access, a server can redirect to a lesser version, which has an id of its own.
            var isOther = services.Count > 0 && !string.IsNullOrEmpty(x.Description?.Id)
                                             && WebAddress.GetResourceKey(x.Description!.Id) != WebAddress.GetResourceKey(url);
            return x.IsSuccess && !isOther;
        }
    }

    private async Task<DocumentReply> RequestAsync(string url, Credentials? credentials, bool isDocument, CancellationToken cancellationToken)
    {
        var token = credentials is not null && CanSendToken(credentials.Service, new Uri(url)) ? credentials.Token : null;
        using var response = await SendAsync(url, token, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!IsDenied(response)) response.EnsureSuccessStatusCode();

        // Only the status matters for e.g. an image or a video, which can be large.
        var isJson = response.Content.Headers.ContentType?.MediaType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true;
        if (!isDocument && !isJson) return new DocumentReply(response.IsSuccessStatusCode, null, null);

        var content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        // Reads the id and services of any kind of document; the rest doesn't matter here.
        return new DocumentReply(response.IsSuccessStatusCode, content, LenientJson.TryRead(content, Service.FromInfoJson));
    }

    private void Register(string url, IReadOnlyList<AccessService> services)
    {
        if (services.Count == 0) return;

        lock (_servicesByResource) _servicesByResource[WebAddress.GetResourceKey(url)] = services;
    }

    private IReadOnlyList<AccessService> FindServices(string resourceKey)
    {
        lock (_servicesByResource)
        {
            for (var key = resourceKey; key.Length > 0; key = key[..Math.Max(key.LastIndexOf('/'), 0)])
                if (_servicesByResource.TryGetValue(key, out var services))
                    return services;
        }

        return [];
    }

    private bool CanSendToken(AccessService service, Uri url)
    {
        var tokenService = new Uri(service.TokenUrl);
        return TokenScope.IsAsSecure(tokenService, url) && _options.CanSendToken(tokenService, url);
    }

    // ---- HTTP

    private static bool IsDenied(HttpResponseMessage response)
    {
        return response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;
    }

    private Task<HttpResponseMessage> SendAsync(string url, string? token, HttpCompletionOption completion, CancellationToken cancellationToken)
    {
        return _retry.SendAsync(url, async () =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.ParseAdd("application/ld+json, application/json;q=0.9, */*;q=0.8");
            if (token is not null) AccessTokenHandler.AddToken(request, token);
            return await _httpClient.SendAsync(request, completion, cancellationToken).ConfigureAwait(false);
        }, cancellationToken);
    }

    private sealed record Credentials(AccessService Service, string Token);

    private sealed record DocumentReply(bool IsSuccess, string? Content, Service? Description);
}
