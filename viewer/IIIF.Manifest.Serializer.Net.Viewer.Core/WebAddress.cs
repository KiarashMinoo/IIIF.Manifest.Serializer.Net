namespace IIIF.Manifests.Serializer.Viewer;

internal static class WebAddress
{
    private const string InfoJson = "/info.json";
    private const string SchemeEnd = "://";

    /// <summary>
    ///     Accepts http and https only. The addresses come from documents of unknown origin and end up in a browser
    ///     window, where e.g. a <c>file:</c> URL would do harm.
    /// </summary>
    public static bool IsValid(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    public static string AddParameters(string url, params (string Name, string Value)[] parameters)
    {
        var address = url.Split('#')[0];
        var separator = address.Contains('?') ? '&' : '?';
        return address + separator + string.Join("&", parameters.Select(x => $"{x.Name}={Uri.EscapeDataString(x.Value)}"));
    }

    /// <summary>
    ///     Makes ids comparable. Servers often mix http and https in ids, and an image service is the same resource as
    ///     its <c>info.json</c>.
    /// </summary>
    public static string GetResourceKey(string url)
    {
        var address = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsoluteUri : url;
        address = address.Split('?', '#')[0].TrimEnd('/');
        if (address.EndsWith(InfoJson, StringComparison.Ordinal)) address = address[..^InfoJson.Length];

        var scheme = address.IndexOf(SchemeEnd, StringComparison.Ordinal);
        return scheme < 0 ? address : address[(scheme + SchemeEnd.Length)..];
    }
}
