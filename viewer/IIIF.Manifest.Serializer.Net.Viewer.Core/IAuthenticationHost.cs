namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     The browser windows that signing in needs. Implemented by the application, e.g. with a web view. Both
///     methods must use the same cookies, and the <see cref="System.Net.Http.HttpClient" /> instances that load
///     images need those cookies too: with them, not with the token, servers protect the images.
/// </summary>
/// <remarks>Can be called from background threads, so an implementation has to switch to its UI thread.</remarks>
public interface IAuthenticationHost
{
    /// <summary>
    ///     Opens a web page in a window or tab of its own, which should show the address, and completes when the
    ///     user or the page has closed it.
    /// </summary>
    /// <param name="url">The page, always an http or https URL.</param>
    /// <param name="cancellationToken">Closes the window.</param>
    Task OpenWindowAsync(string url, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Loads <see cref="AccessTokenRequest.Url" /> in a hidden frame, inside a page whose origin is
    ///     <see cref="AuthenticationOptions.Origin" />, and returns the JSON of the message the frame posts to that
    ///     page. Ignore messages from other origins, and those for which <see cref="AccessTokenRequest.IsResponse" />
    ///     is false.
    /// </summary>
    /// <param name="request">What to request.</param>
    /// <param name="cancellationToken">Canceled after <see cref="AuthenticationOptions.TokenTimeout" />.</param>
    Task<string> GetTokenMessageAsync(AccessTokenRequest request, CancellationToken cancellationToken = default);
}
