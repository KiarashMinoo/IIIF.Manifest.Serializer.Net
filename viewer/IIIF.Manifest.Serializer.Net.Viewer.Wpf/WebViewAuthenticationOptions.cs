using System.IO;
using System.Windows;

namespace IIIF.Manifests.Serializer.Viewer.Wpf;

/// <summary>
///     Settings of a <see cref="WebViewAuthenticationHost" />.
/// </summary>
public sealed record WebViewAuthenticationOptions
{
    /// <summary>
    ///     Origin that servers see as the address of this application, and that they post access tokens to. It doesn't
    ///     have to exist, since the page is served from memory. Set your own if an institution only admits known
    ///     origins. Defaults to <c>https://iiif-viewer.example</c>.
    /// </summary>
    public string Origin { get; init; } = "https://iiif-viewer.example";

    /// <summary>
    ///     Where the browser keeps its cookies and cache. Users stay signed in after a restart if the institution
    ///     allows it, so don't share the folder between users. Defaults to a folder for this application in
    ///     <c>%LOCALAPPDATA%</c>.
    /// </summary>
    public string UserDataFolder { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppDomain.CurrentDomain.FriendlyName, "IIIF.Viewer.WebView2");

    /// <summary>Returns the window that the sign-in window belongs to. By default, the active window of the application.</summary>
    public Func<Window?> GetOwner { get; init; } = () => Application.Current?.Windows.OfType<Window>().FirstOrDefault(x => x.IsActive);
}
