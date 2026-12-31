namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Obtains, keeps and renews access tokens.
/// </summary>
internal sealed class AccessTokenStore(IAuthenticationHost host, AuthenticationOptions options) : IDisposable
{
    private readonly object _lock = new();

    // Images load in parallel and mostly need the same token. One of them gets it, the others wait.
    private readonly SemaphoreSlim _gate = new(1, 1);

    // Both are keyed by the token service. An access service that failed without the user isn't tried for every image.
    private readonly Dictionary<(bool IsAuth1, string TokenUrl), AuthenticationSession> _sessions = [];
    private readonly HashSet<(bool IsAuth1, string TokenUrl)> _failed = [];

    public IReadOnlyList<AuthenticationSession> Sessions
    {
        get
        {
            lock (_lock) return _sessions.Values.ToList().AsReadOnly();
        }
    }

    public AuthenticationSession? FindSession(AccessService service)
    {
        lock (_lock) return _sessions.GetValueOrDefault(GetKey(service));
    }

    public void Remove(AuthenticationSession session)
    {
        lock (_lock)
        {
            if (FindSession(session.Service) == session) _sessions.Remove(GetKey(session.Service));
        }
    }

    public void ForgetFailures()
    {
        lock (_lock) _failed.Clear();
    }

    /// <summary>
    ///     Returns a token that isn't among the rejected ones, obtaining it if that is possible without the user;
    ///     null otherwise.
    /// </summary>
    public async Task<string?> GetTokenAsync(AccessService service, ICollection<string> rejected, CancellationToken cancellationToken)
    {
        if (FindUsableToken(service, rejected) is { } available) return available;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (FindUsableToken(service, rejected) is { } arrived) return arrived;

            if (FindSession(service) is { } session)
            {
                var isRecent = DateTimeOffset.UtcNow - session.ObtainedAt < options.RenewRejectedTokensAfter;
                if (!session.IsExpired && isRecent) return null; // the user is known, but not allowed

                if ((await RequestAndStoreAsync(service, cancellationToken).ConfigureAwait(false)).Token is { } renewed) return renewed;

                Remove(session);
                if (service.Pattern == AccessPattern.External) MarkAsFailed(service);
            }

            if (service.NeedsUser || HasFailed(service)) return null;

            if (service.Url is not null) await host.OpenWindowAsync(GetWindowUrl(service), cancellationToken).ConfigureAwait(false);
            var response = await RequestAndStoreAsync(service, cancellationToken).ConfigureAwait(false);
            if (response.Token is null) MarkAsFailed(service);
            return response.Token;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Lets the user sign in and requests a token, whether or not there already is one.</summary>
    public async Task<AccessTokenResponse> SignInAsync(AccessService service, CancellationToken cancellationToken)
    {
        // Outside the gate: this takes as long as the user needs, and images of other institutions shouldn't wait.
        await host.OpenWindowAsync(GetWindowUrl(service), cancellationToken).ConfigureAwait(false);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await RequestAndStoreAsync(service, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _gate.Dispose();
    }

    private static (bool IsAuth1, string TokenUrl) GetKey(AccessService service)
    {
        return (service.IsAuth1, service.TokenUrl);
    }

    private string GetWindowUrl(AccessService service)
    {
        return WebAddress.AddParameters(service.Url!, ("origin", options.Origin));
    }

    private string? FindUsableToken(AccessService service, ICollection<string> rejected)
    {
        return FindSession(service) is { IsExpired: false } session && !rejected.Contains(session.Token) ? session.Token : null;
    }

    private bool HasFailed(AccessService service)
    {
        lock (_lock) return _failed.Contains(GetKey(service));
    }

    private void MarkAsFailed(AccessService service)
    {
        lock (_lock) _failed.Add(GetKey(service));
    }

    private async Task<AccessTokenResponse> RequestAndStoreAsync(AccessService service, CancellationToken cancellationToken)
    {
        var request = new AccessTokenRequest(service, options.Origin);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.TokenTimeout);

        string message;
        try
        {
            message = await host.GetTokenMessageAsync(request, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new AccessTokenResponse(); // the page never posted anything
        }

        var response = request.ReadResponse(message);
        if (response.Token is { } token)
        {
            lock (_lock) _sessions[GetKey(service)] = new AuthenticationSession(service, token, response.ExpiresIn);
        }

        return response;
    }
}
