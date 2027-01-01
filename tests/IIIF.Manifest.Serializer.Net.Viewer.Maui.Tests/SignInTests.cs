using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Viewer.Tests;
using Microsoft.Maui.Controls;
using Xunit;

namespace IIIF.Manifests.Serializer.Viewer.Maui.Tests;

/// <summary>
///     Signs in at a server on this computer. Since there is no browser without a platform, a simple one that follows the
///     pages of that server takes its place.
/// </summary>
public sealed class SignInTests : IDisposable
{
    private readonly AuthServer _server = new();
    private readonly ContentPage _root = new();

    private WebViewAuthenticationOptions Options => new() { GetNavigation = () => _root.Navigation };

    private SignInPage? OpenPage => _root.Navigation.ModalStack.OfType<SignInPage>().FirstOrDefault();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Host_Should_SignIn_AndSendTheCookiesOfTheBrowser(bool isAuth1)
    {
        return UiThread.RunAsync(async () =>
        {
            _server.IsAuth1 = isAuth1;
            using var host = new WebViewAuthenticationHost(Options, _ => new FakeBrowser(_server));
            using var client = ViewerConnection.CreateHttpClient(host.CreateHandler());
            using var authenticator = new ContentAuthenticator(client, host, new AuthenticationOptions { Origin = host.Origin });
            using var imageClient = ViewerConnection.CreateHttpClient(new AccessTokenHandler(authenticator, host.CreateHandler()));
            using var connection = new ViewerConnection(new CanvasImageLoader(authenticator), new Skia.HttpImageDataProvider(imageClient), authenticator);
            using var screen = await Screen.ShowAsync(new IiifManifestViewer
            {
                Connection = connection, Manifest = IiifSerializer.DeserializeManifest(_server.CreateManifest(isAuth1))
            });
            var viewer = screen.Viewer;
            viewer.RestrictedImages.Should().ContainSingle().Which.Access.Status.Should().Be(AccessStatus.Denied);
            viewer.MessageBar.IsVisible.Should().BeTrue();

            viewer.MessageBar.SignInButtons.Single().SendClicked();
            await UiThread.WaitUntilAsync(() => viewer.RestrictedImages.Count == 0, "the user is signed in");
            await screen.WaitUntilIdleAsync();

            screen.GetColor(0.5, 0.5).Should().Be(SkiaSharp.SKColors.Lime);
            viewer.MessageBar.IsVisible.Should().BeFalse();
            OpenPage.Should().BeNull("a script has closed the page");
        });
    }

    [Fact]
    public Task ClosingThePage_Should_ShowTheErrorOfTheServer()
    {
        return UiThread.RunAsync(async () =>
        {
            _server.LogsInByItself = false;
            using var host = new WebViewAuthenticationHost(Options, _ => new FakeBrowser(_server));
            using var client = ViewerConnection.CreateHttpClient(host.CreateHandler());
            using var authenticator = new ContentAuthenticator(client, host, new AuthenticationOptions { Origin = host.Origin });
            using var connection = new ViewerConnection(new CanvasImageLoader(authenticator), new Skia.HttpImageDataProvider(client), authenticator);
            using var screen = await Screen.ShowAsync(new IiifManifestViewer
            {
                Connection = connection, Manifest = IiifSerializer.DeserializeManifest(_server.CreateManifest(false))
            });
            var bar = screen.Viewer.MessageBar;

            bar.SignInButtons.Single().SendClicked();
            await UiThread.WaitUntilAsync(() => OpenPage is not null, "the login page is shown");
            OpenPage!.Address.Text.Should().StartWith(_server.Url + "/login?origin=https%3A%2F%2Fiiif-viewer.example");
            OpenPage.CloseButton.SendClicked();

            await UiThread.WaitUntilAsync(() => bar.SignInError.Length > 0, "an error is shown");
            bar.SignInError.Should().Be("Not logged in");
            OpenPage.Should().BeNull();
        });
    }

    [Fact]
    public Task OpenWindowAsync_Should_CloseThePage_WhenCanceled()
    {
        return UiThread.RunAsync(async () =>
        {
            _server.LogsInByItself = false;
            using var host = new WebViewAuthenticationHost(Options, _ => new FakeBrowser(_server));
            using var cancellation = new CancellationTokenSource();

            var opening = Task.Run(() => host.OpenWindowAsync(_server.Url + "/login", cancellation.Token));
            await UiThread.WaitUntilAsync(() => OpenPage is not null, "the page is open");
            await cancellation.CancelAsync();

            await opening.Awaiting(x => x).Should().ThrowAsync<OperationCanceledException>();
            OpenPage.Should().BeNull();
        });
    }

    [Fact]
    public Task OpenWindowAsync_Should_CloseThePage_WhenTheBrowserFails()
    {
        return UiThread.RunAsync(async () =>
        {
            using var host = new WebViewAuthenticationHost(Options, _ => new FakeBrowser(_server) { Error = new InvalidOperationException("No browser") });

            await host.Awaiting(x => x.OpenWindowAsync(_server.Url + "/login")).Should().ThrowAsync<InvalidOperationException>().WithMessage("No browser");

            OpenPage.Should().BeNull();
        });
    }

    [Theory]
    [InlineData("viewer.example.org")]
    [InlineData("file:///C:/")]
    public Task Constructor_Should_RejectAnOriginThatIsNoWebAddress(string origin)
    {
        return UiThread.RunAsync(() =>
        {
            new Action(() => _ = new WebViewAuthenticationHost(Options with { Origin = origin }, _ => new FakeBrowser(_server))).Should().Throw<ArgumentException>();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Constructor_Should_TellThatThereIsNoBrowser()
    {
        return UiThread.RunAsync(() =>
        {
            new Action(() => ViewerConnection.CreateWithSignIn()).Should().Throw<PlatformNotSupportedException>();
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData("https://example.org/token", true)]
    [InlineData("https://login.example.org/", false)]
    [InlineData("http://example.org/token", false)]
    [InlineData(null, false)]
    public void TokenMessage_Should_ComeFromTheService(string? page, bool expected)
    {
        TopLevelScripts.IsFromService("https://EXAMPLE.org/token?messageId=1", page).Should().Be(expected);
    }

    [Fact]
    public void JavaScript_Should_CarryAnyString()
    {
        JavaScript.Quote("a\"b\\</script>\n").Should().NotContainAny("</script>", "\n");
        JavaScript.ReadStrings($"[{JavaScript.Quote("a\"b\\</script>\n")}]").Should().Equal("a\"b\\</script>\n");
        JavaScript.ReadStrings("null").Should().BeEmpty();
    }

    public void Dispose()
    {
        _server.Dispose();
    }

    private sealed class FakeBrowser(AuthServer server) : IPlatformBrowser
    {
        private readonly ContainerCookieJar _cookies = new();

        public Exception? Error { get; init; }

        public ICookieJar Cookies => _cookies;

        public Task OpenAsync(WebView view, string url, Action close)
        {
            if (Error is not null) throw Error;
            if (!server.LogsInByItself) return Task.CompletedTask;

            _cookies.Store(new Uri(server.Url), "image-session=member; Path=/");
            close();
            return Task.CompletedTask;
        }

        public async Task<string> GetTokenMessageAsync(AccessTokenRequest request, CancellationToken cancellationToken)
        {
            await Task.Yield();
            return _cookies.GetHeader(new Uri(server.Url)).Length > 0
                ? $$"""{ "type": "AuthAccessToken2", "messageId": "{{request.MessageId}}", "accessToken": "secret", "expiresIn": 3600 }"""
                : $$"""{ "type": "AuthAccessTokenError2", "profile": "missingAspect", "messageId": "{{request.MessageId}}", "heading": { "en": ["Not logged in"] } }""";
        }

        public Task UpdateCookiesAsync()
        {
            return Task.CompletedTask;
        }

        public Task ClearCookiesAsync()
        {
            _cookies.Cookies.Clear();
            return Task.CompletedTask;
        }

        public void Dispose()
        {
        }
    }
}
