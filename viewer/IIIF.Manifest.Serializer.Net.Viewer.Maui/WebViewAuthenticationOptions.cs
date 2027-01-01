namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     Settings of a <see cref="WebViewAuthenticationHost" />.
/// </summary>
public sealed record WebViewAuthenticationOptions
{
    /// <summary>
    ///     Origin that servers see as the address of this application, and that they post access tokens to. It doesn't
    ///     have to exist. Set your own if an institution only admits known origins. Defaults to
    ///     <c>https://iiif-viewer.example</c>.
    /// </summary>
    public string Origin { get; init; } = "https://iiif-viewer.example";

    /// <summary>
    ///     Where the browser keeps its cookies and cache on Windows. Don't share the folder between users. Defaults to a
    ///     folder for this application in <c>%LOCALAPPDATA%</c>. The other platforms have a single place for all browsers
    ///     of the application, and ignore this.
    /// </summary>
    public string UserDataFolder { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppDomain.CurrentDomain.FriendlyName, "IIIF.Viewer.WebView2");

    /// <summary>
    ///     Returns where to show the sign-in page, as a modal page. By default, in the first window of the application.
    /// </summary>
    public Func<INavigation?> GetNavigation { get; init; } = () => Application.Current?.Windows.FirstOrDefault()?.Page?.Navigation;

    /// <summary>Text of the button that closes the sign-in page.</summary>
    public string CloseText { get; init; } = "Close";
}
