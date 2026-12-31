using IIIF.Manifests.Serializer.Properties;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     A service that has granted the user access, for offering to sign out.
/// </summary>
public sealed class AuthenticationSession
{
    internal AuthenticationSession(AccessService service, string token, int? expiresIn)
    {
        Service = service;
        Token = token;
        ObtainedAt = DateTimeOffset.UtcNow;
        ExpiresAt = expiresIn is { } seconds ? ObtainedAt.AddSeconds(seconds) : null;
    }

    /// <summary>Names the institution; can be empty if the user didn't have to do anything for this session.</summary>
    public IReadOnlyCollection<Label> Label => Service.Label;

    /// <summary>Text for the sign-out button; empty if the service gave none.</summary>
    public IReadOnlyCollection<Label> LogoutLabel => Service.LogoutLabel;

    /// <summary>Whether the service has a page for logging out. If not, signing out only forgets the token.</summary>
    public bool HasLogoutPage => Service.LogoutUrl is not null;

    internal AccessService Service { get; }

    internal string Token { get; }

    internal DateTimeOffset ObtainedAt { get; }

    internal DateTimeOffset? ExpiresAt { get; }

    internal bool IsExpired => ExpiresAt <= DateTimeOffset.UtcNow;
}
