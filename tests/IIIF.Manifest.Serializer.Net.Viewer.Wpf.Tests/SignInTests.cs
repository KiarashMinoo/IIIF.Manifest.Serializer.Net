using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using AwesomeAssertions;
using Xunit;

namespace IIIF.Manifests.Serializer.Viewer.Wpf.Tests;

/// <summary>
///     Signs in with a real browser, at a server on this computer. Windows show up on the screen for a moment.
/// </summary>
public sealed class SignInTests : IDisposable
{
    private readonly AuthServer _server = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "iiif-viewer-tests", Guid.NewGuid().ToString("N"));

    private WebViewAuthenticationOptions Options => new() { UserDataFolder = _folder };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task RestrictedImage_Should_BeShownAfterSigningIn_AndNotAfterSigningOut(bool isAuth1)
    {
        return WpfThread.RunAsync(async () =>
        {
            _server.IsAuth1 = isAuth1;
            using var connection = ViewerConnection.CreateWithSignIn(Options);
            using var window = await ViewerWindow.ShowAsync(new IiifManifestViewer
            {
                Connection = connection, Manifest = IiifSerializer.DeserializeManifest(_server.CreateManifest(isAuth1))
            });
            var viewer = window.Viewer;
            viewer.RestrictedImages.Should().ContainSingle().Which.Access.Status.Should().Be(AccessStatus.Denied);
            viewer.LoadError.Should().BeNull();

            FindButton(viewer).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await WpfThread.WaitUntilAsync(() => viewer.RestrictedImages.Count == 0, "the user is signed in");
            await window.WaitUntilIdleAsync();

            window.GetColor(0.5, 0.5).Should().Be(Colors.Lime);
            _server.Requests.Should().Contain("GET /done", "the page has closed the window by itself after several navigations");
            (FindSignInWindow() is null).Should().BeTrue();

            connection.AuthenticationHost!.Cookies.GetAllCookies().Should().NotBeEmpty();
            await connection.AuthenticationHost.ClearCookiesAsync();
            connection.AuthenticationHost.Cookies.GetAllCookies().Should().BeEmpty();

            if (isAuth1) return; // this server has no logout for 1.0

            await connection.Authenticator!.SignOutAsync(connection.Authenticator.Sessions.Single());
            await WpfThread.WaitUntilAsync(() => viewer.RestrictedImages.Count == 1, "the user is signed out");
            await window.WaitUntilIdleAsync();
            window.GetColor(0.5, 0.2).Should().NotBe(Colors.Lime);
        });
    }

    [Fact]
    public Task ClosingTheWindow_Should_ShowTheErrorOfTheServer()
    {
        return WpfThread.RunAsync(async () =>
        {
            _server.LogsInByItself = false;
            using var connection = ViewerConnection.CreateWithSignIn(Options);
            using var window = await ViewerWindow.ShowAsync(new IiifManifestViewer { Connection = connection, Manifest = IiifSerializer.DeserializeManifest(_server.CreateManifest(false)) });

            FindButton(window.Viewer).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await WpfThread.WaitUntilAsync(() => FindSignInWindow()?.Title == "Example Library", "the login page is shown");
            ((TextBox)((DockPanel)FindSignInWindow()!.Content).Children[0]).Text.Should().StartWith(_server.Url + "/login?origin=https%3A%2F%2Fiiif-viewer.example");
            FindSignInWindow()!.Close();

            var error = (TextBlock)window.Viewer.FindName("SignInError");
            await WpfThread.WaitUntilAsync(() => error.Text.Length > 0, "an error is shown");
            error.Text.Should().Be("Not logged in");
            FindButton(window.Viewer).IsEnabled.Should().BeTrue();
        });
    }

    [Fact]
    public Task OpenWindowAsync_Should_CloseTheWindow_WhenCanceled()
    {
        return WpfThread.RunAsync(async () =>
        {
            _server.LogsInByItself = false;
            using var host = new WebViewAuthenticationHost(Options);
            using var cancellation = new CancellationTokenSource();

            var opening = Task.Run(() => host.OpenWindowAsync(_server.Url + "/login", cancellation.Token));
            await WpfThread.WaitUntilAsync(() => FindSignInWindow() is not null, "the window is open");
            await cancellation.CancelAsync();

            await opening.Awaiting(x => x).Should().ThrowAsync<OperationCanceledException>();
            (FindSignInWindow() is null).Should().BeTrue();
        });
    }

    [Fact]
    public Task Cookies_Should_FollowTheBrowser_AndBeClearedOnRequest()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var host = new WebViewAuthenticationHost(Options);

            await host.OpenWindowAsync(_server.Url + "/login");
            host.Cookies.GetAllCookies().Select(x => x.Name).Should().BeEquivalentTo("frame-session", "image-session");

            await host.OpenWindowAsync(_server.Url + "/logout");
            host.Cookies.GetAllCookies().Should().BeEmpty();

            await host.OpenWindowAsync(_server.Url + "/login");
            await host.ClearCookiesAsync();
            host.Cookies.GetAllCookies().Should().BeEmpty();
            await host.OpenWindowAsync(_server.Url + "/done");
            host.Cookies.GetAllCookies().Should().BeEmpty("they are gone from the browser as well");
        });
    }

    [Fact]
    public void BrowserCookies_Should_KeepHostCookiesToTheirHost()
    {
        var cookies = new BrowserCookies();

        cookies.Update([new Cookie("host", "1", "/", "example.org"), new Cookie("domain", "1", "/", ".example.org")]);

        cookies.Container.GetCookieHeader(new Uri("https://example.org/")).Should().Contain("host=1").And.Contain("domain=1");
        cookies.Container.GetCookieHeader(new Uri("https://images.example.org/")).Should().Be("domain=1");

        cookies.Update([]);
        cookies.Container.GetAllCookies().Should().BeEmpty();
    }

    [Theory]
    [InlineData("viewer.example.org")]
    [InlineData("file:///C:/")]
    public void Constructor_Should_RejectAnOriginThatIsNoWebAddress(string origin)
    {
        new Action(() => _ = new WebViewAuthenticationHost(new WebViewAuthenticationOptions { Origin = origin })).Should().Throw<ArgumentException>();
    }

    public void Dispose()
    {
        _server.Dispose();
        try
        {
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The browser takes a moment to close. The folder is a temporary one.
        }
    }

    private static Button FindButton(DependencyObject parent)
    {
        return FindAll(parent).OfType<Button>().First(x => x.DataContext is PromptItem);
    }

    private static System.Collections.Generic.IEnumerable<DependencyObject> FindAll(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var descendant in FindAll(child)) yield return descendant;
        }
    }

    private static SignInWindow? FindSignInWindow()
    {
        return PresentationSource.CurrentSources.OfType<HwndSource>().Select(x => x.RootVisual).OfType<SignInWindow>().FirstOrDefault();
    }
}
