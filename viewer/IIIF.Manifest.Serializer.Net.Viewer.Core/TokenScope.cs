namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Limits where Auth 1.0 tokens are sent. A manifest from anywhere can name the login of an institution, and
///     must not receive the token the user gets there.
/// </summary>
internal static class TokenScope
{
    // The full list of public suffixes changes all the time, so only the common ones are here.
    private static readonly string[] CountrySecondLevels = ["ac", "co", "com", "edu", "go", "gob", "gov", "mil", "ne", "net", "nhs", "or", "org", "sch"];

    private static readonly string[] SharedHosts =
    [
        "amazonaws.com", "azurewebsites.net", "cloudfront.net", "github.io", "gitlab.io", "herokuapp.com", "netlify.app",
        "ngrok.io", "onrender.com", "pages.dev", "vercel.app", "web.app", "workers.dev"
    ];

    public static bool IsSameDomain(Uri tokenService, Uri resource)
    {
        var first = tokenService.IdnHost;
        var second = resource.IdnHost;
        if (string.Equals(first, second, StringComparison.OrdinalIgnoreCase)) return true;
        if (tokenService.HostNameType != UriHostNameType.Dns || resource.HostNameType != UriHostNameType.Dns) return false;

        return IsSubdomain(first, second) || IsSubdomain(second, first)
               || (GetParent(first) is { } parent && string.Equals(parent, GetParent(second), StringComparison.OrdinalIgnoreCase) && !IsPublicSuffix(parent));
    }

    /// <summary>Whether sending something secret from one URL to the other keeps it as protected as it was.</summary>
    public static bool IsAsSecure(Uri tokenService, Uri resource)
    {
        return resource.Scheme == Uri.UriSchemeHttps || tokenService.Scheme == Uri.UriSchemeHttp;
    }

    private static bool IsSubdomain(string host, string domain)
    {
        return !IsPublicSuffix(domain) && host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);
    }

    private static string? GetParent(string host)
    {
        var dot = host.IndexOf('.');
        return dot < 0 ? null : host[(dot + 1)..];
    }

    private static bool IsPublicSuffix(string domain)
    {
        var labels = domain.Split('.');
        return labels.Length < 2
               || SharedHosts.Contains(domain, StringComparer.OrdinalIgnoreCase)
               || (labels.Length == 2 && labels[1].Length == 2 && CountrySecondLevels.Contains(labels[0], StringComparer.OrdinalIgnoreCase));
    }
}
