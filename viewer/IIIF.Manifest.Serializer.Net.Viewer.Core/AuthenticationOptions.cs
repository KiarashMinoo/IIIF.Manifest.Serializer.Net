namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Settings of a <see cref="ContentAuthenticator" />.
/// </summary>
public sealed record AuthenticationOptions
{
    /// <summary>
    ///     Origin of the page that receives the access token, e.g. <c>https://viewer.example.org</c>. For a web view
    ///     that is the origin of the page it shows, since the server only posts the token to this origin.
    /// </summary>
    public string Origin { get; init; } = string.Empty;

    /// <summary>How long to wait for an access token. The user isn't involved in this step. Defaults to 30 seconds.</summary>
    public TimeSpan TokenTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    ///     A token that is rejected when it is older than this is renewed once, since the server may have ended it
    ///     early. A newer one means that the user isn't allowed to see the content. Defaults to one minute.
    /// </summary>
    public TimeSpan RenewRejectedTokensAfter { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>
    ///     Decides whether an Auth 1.0 token may be sent to a resource, given the URL of the token service and that
    ///     of the resource. The specification forbids sending it to other domains, but what counts as one domain
    ///     can't be told reliably from a host name. By default the hosts must be equal, or one a subdomain of the
    ///     other, or both subdomains of the same domain, where well-known shared ones like <c>ac.uk</c> or <c>github.io</c> don't count.
    ///     Set this when the services of an institution use unrelated domains, or to be stricter.
    /// </summary>
    public Func<Uri, Uri, bool> CanSendToken { get; init; } = TokenScope.IsSameDomain;
}
