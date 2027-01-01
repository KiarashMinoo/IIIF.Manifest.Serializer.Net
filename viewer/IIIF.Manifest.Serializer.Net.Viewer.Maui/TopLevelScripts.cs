namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     Scripts for browsers that can run one before those of a page, which is how Windows and Apple devices are used here.
/// </summary>
/// <remarks>
///     The token service is opened as a page of its own there, not in a frame. WebKit keeps cookies from frames of another
///     site, so the server wouldn't recognize the user. In a page without a parent, <c>parent</c> is the window itself, so
///     its <c>postMessage</c> receives the token.
/// </remarks>
internal static class TopLevelScripts
{
    /// <summary>Reports <c>window.close()</c>, which browsers ignore in windows that no script has opened.</summary>
    /// <param name="post">Name of the function that sends a string to the application.</param>
    public static string Close(string post)
    {
        return $"window.close = () => {post}('close');";
    }

    /// <summary>Passes on messages that are meant for the origin of the application, like a browser does.</summary>
    /// <param name="post">Name of the function that sends a string to the application.</param>
    /// <param name="origin">Origin of the application.</param>
    public static string Token(string post, string origin)
    {
        return $$"""
                 window.postMessage = (message, options) => {
                     const target = typeof options === 'string' ? options : options?.targetOrigin;
                     if (target === '*' || (target && target !== '/' && new URL(target).origin === {{JavaScript.Quote(origin)}})) {{post}}(JSON.stringify(message) ?? '');
                 };
                 """;
    }

    /// <summary>Whether a message comes from the token service itself, not from a page it has forwarded to.</summary>
    public static bool IsFromService(string serviceUrl, string? pageUrl)
    {
        return Uri.TryCreate(pageUrl, UriKind.Absolute, out var page) && Uri.Compare(page, new Uri(serviceUrl), UriComponents.SchemeAndServer, UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) == 0;
    }
}
