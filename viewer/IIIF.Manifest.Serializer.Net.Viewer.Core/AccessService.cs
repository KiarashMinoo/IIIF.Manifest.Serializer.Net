using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Properties.Services.Auth2;
using IIIF.Manifests.Serializer.Shared.Service;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     The interaction patterns of both Auth versions, in the order in which they are tried.
/// </summary>
internal enum AccessPattern
{
    External,
    Kiosk,
    Clickthrough,
    Login // "active" in 2.0
}

/// <summary>
///     A way to get access, together with its token and logout services: what Auth 1.0's access cookie service and
///     Auth 2.0's access service have in common.
/// </summary>
internal sealed record AccessService(AccessPattern Pattern, bool IsAuth1, string TokenUrl)
{
    /// <summary>The page to open; null for <see cref="AccessPattern.External" />.</summary>
    public string? Url { get; private init; }

    public string? LogoutUrl { get; private init; }

    public IReadOnlyCollection<Label> LogoutLabel { get; private init; } = [];

    public IReadOnlyCollection<Label> Label { get; private init; } = [];

    public IReadOnlyCollection<Label> Heading { get; private init; } = [];

    public IReadOnlyCollection<Label> Note { get; private init; } = [];

    public IReadOnlyCollection<Label> ConfirmLabel { get; private init; } = [];

    public IReadOnlyCollection<Label> ErrorHeading { get; private init; } = [];

    public IReadOnlyCollection<Label> ErrorNote { get; private init; } = [];

    public bool NeedsUser => Pattern is AccessPattern.Clickthrough or AccessPattern.Login;

    public static IReadOnlyList<AccessService> FromAuth1(IEnumerable<IBaseService> services)
    {
        return Sort(services.OfType<AuthService1>().Select(FromAuth1));
    }

    public static IReadOnlyList<AccessService> FromAuth2(AuthProbeService2 probe)
    {
        return Sort(probe.AccessServices.Select(FromAuth2));
    }

    public static IReadOnlyCollection<Label> ToLabels(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? [] : [new Label(text)];
    }

    // Incomplete services, and patterns of later versions, are left out: nothing can be done with them.
    private static IReadOnlyList<AccessService> Sort(IEnumerable<AccessService?> services)
    {
        return services.OfType<AccessService>()
            .Where(x => WebAddress.IsValid(x.TokenUrl) && (x.Pattern == AccessPattern.External || WebAddress.IsValid(x.Url)))
            .OrderBy(x => x.Pattern)
            .ToList().AsReadOnly();
    }

    private static AccessService? FromAuth1(AuthService1 service)
    {
        AccessPattern? pattern = GetProfileName(service) switch
        {
            "external" => AccessPattern.External,
            "kiosk" => AccessPattern.Kiosk,
            "clickthrough" => AccessPattern.Clickthrough,
            "login" => AccessPattern.Login,
            _ => null
        };
        var related = service.Service.OfType<AuthService1>().ToList();
        if (pattern is null || related.FirstOrDefault(x => GetProfileName(x) == "token") is not { } token) return null;

        var logout = related.FirstOrDefault(x => GetProfileName(x) == "logout");
        return new AccessService(pattern.Value, true, token.Id)
        {
            Url = pattern == AccessPattern.External ? null : service.Id,
            LogoutUrl = WebAddress.IsValid(logout?.Id) ? logout!.Id : null,
            LogoutLabel = ToLabels(logout?.Label),
            Label = ToLabels(service.Label),
            Heading = ToLabels(service.Header),
            Note = ToLabels(service.Description),
            ConfirmLabel = ToLabels(service.ConfirmLabel),
            ErrorHeading = ToLabels(service.FailureHeader),
            ErrorNote = ToLabels(service.FailureDescription)
        };
    }

    private static AccessService? FromAuth2(AuthAccessService2 service)
    {
        AccessPattern? pattern = service.Profile switch
        {
            "external" => AccessPattern.External,
            "kiosk" => AccessPattern.Kiosk,
            "active" => AccessPattern.Login,
            _ => null
        };
        if (pattern is null || service.Service.OfType<AuthAccessTokenService2>().FirstOrDefault() is not { } token) return null;

        var logout = service.Service.OfType<AuthLogoutService2>().FirstOrDefault();
        return new AccessService(pattern.Value, false, token.Id)
        {
            Url = pattern == AccessPattern.External ? null : service.Id,
            LogoutUrl = WebAddress.IsValid(logout?.Id) ? logout!.Id : null,
            LogoutLabel = logout?.Label ?? [],
            Label = service.Label,
            Heading = service.Heading,
            Note = service.Note,
            ConfirmLabel = service.ConfirmLabel,
            ErrorHeading = token.ErrorHeading,
            ErrorNote = token.ErrorNote
        };
    }

    private static string? GetProfileName(AuthService1 service)
    {
        return service.Profile?.Split('/')[^1];
    }
}
