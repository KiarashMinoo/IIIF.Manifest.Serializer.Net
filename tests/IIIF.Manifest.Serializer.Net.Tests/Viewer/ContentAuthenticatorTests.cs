using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Shared.Service;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Tests.Viewer;

public class ContentAuthenticatorTests
{
    private const string Image = "https://images.example.org/iiif/1";
    private const string InfoUrl = Image + "/info.json";
    private const string LesserImage = "https://images.example.org/iiif/1-small";
    private const string Probe = "https://auth.example.org/probe";
    private const string Login = "https://auth.example.org/login";
    private const string TokenUrl = "https://auth.example.org/token";
    private const string Logout = "https://auth.example.org/logout";

    private readonly FakeServer _server = new();
    private readonly FakeHost _host = new();

    private ContentAuthenticator CreateAuthenticator(AuthenticationOptions? options = null)
    {
        return new ContentAuthenticator(new HttpClient(_server), _host, (options ?? new AuthenticationOptions()) with { Origin = "https://viewer.example.com/" });
    }

    private static string Auth1Service(string pattern, string url = Login, string tokenUrl = TokenUrl)
    {
        return $$"""
                 {
                   "@context": "http://iiif.io/api/auth/1/context.json", "@id": "{{url}}", "profile": "http://iiif.io/api/auth/1/{{pattern}}",
                   "label": "{{pattern}} at Example", "header": "Please Log In", "description": "Account needed", "confirmLabel": "Go",
                   "failureHeader": "Failed", "failureDescription": "Ask Bob",
                   "service": [
                     { "@id": "{{tokenUrl}}", "profile": "http://iiif.io/api/auth/1/token" },
                     { "@id": "{{Logout}}", "profile": "http://iiif.io/api/auth/1/logout", "label": "Log out" }
                   ]
                 }
                 """;
    }

    private static string Auth2Service(string pattern, string url = Login, string tokenUrl = TokenUrl)
    {
        var id = pattern == "external" ? "" : $"\"id\": \"{url}\",";
        return $$"""
                 {
                   {{id}} "type": "AuthAccessService2", "profile": "{{pattern}}",
                   "label": { "en": ["Login"], "de": ["Anmelden"] }, "heading": { "en": ["Please Log In"] },
                   "service": [
                     { "id": "{{tokenUrl}}", "type": "AuthAccessTokenService2", "errorHeading": { "en": ["No token"] } },
                     { "id": "{{Logout}}", "type": "AuthLogoutService2", "label": { "en": ["Log out"] } }
                   ]
                 }
                 """;
    }

    private static string ProbeService(params string[] accessServices)
    {
        return $$"""{ "id": "{{Probe}}", "type": "AuthProbeService2", "errorHeading": { "en": ["Restricted"] }, "service": [{{string.Join(",", accessServices)}}] }""";
    }

    private static string Info(string id = Image, params string[] services)
    {
        return $$"""
                 {
                   "@context": "http://iiif.io/api/image/2/context.json", "@id": "{{id}}", "protocol": "http://iiif.io/api/image",
                   "profile": ["http://iiif.io/api/image/2/level2.json"], "width": 1000, "height": 2000,
                   "tiles": [{ "width": 512, "scaleFactors": [1, 2] }], "service": [{{string.Join(",", services)}}]
                 }
                 """;
    }

    private static string ProbeResult(int status, string more = "")
    {
        return $$"""{ "@context": "http://iiif.io/api/auth/2/context.json", "type": "AuthProbeResult2", "status": {{status}} {{more}} }""";
    }

    // A probe or info.json that accepts one token.
    private static Func<string?, (int, string)> Accepting(string token, (int, string) granted, (int, string) denied)
    {
        return x => x == token ? granted : denied;
    }

    private void ServeAuth1(params string[] services)
    {
        _server.Responses[InfoUrl] = Accepting("t1", (200, Info(Image, services)), (401, Info(Image, services)));
    }

    private void ServeAuth2(string denied = "")
    {
        _server.Responses[Probe] = Accepting("t1", (200, ProbeResult(200)), (200, ProbeResult(401, denied)));
        _server.Responses[InfoUrl] = _ => (200, Info());
    }

    private static CanvasNavigator CreateNavigator(string services = "", string imageService = $$"""{ "id": "{{Image}}", "type": "ImageService2", "profile": "level2" }""")
    {
        return new CanvasNavigator(IiifSerializer.DeserializeManifest(
            $$"""
              {
                "@context": "http://iiif.io/api/presentation/3/context.json", "id": "https://example.org/manifest", "type": "Manifest", "label": { "en": ["m"] },
                "items": [{
                  "id": "https://example.org/c", "type": "Canvas", "width": 100, "height": 200,
                  "items": [{ "id": "https://example.org/p", "type": "AnnotationPage", "items": [{
                    "id": "https://example.org/a", "type": "Annotation", "motivation": "painting", "target": "https://example.org/c",
                    "body": { "id": "https://images.example.org/1.jpg", "type": "Image", "format": "image/jpeg",
                              "service": [{{string.Join(",", new[] { imageService, services }.Where(x => x.Length > 0))}}] }
                  }] }]
                }]
              }
              """));
    }

    private static IReadOnlyCollection<IBaseService> Services(string json)
    {
        return Properties.Services.Service.FromInfoJson(Info(Image, json)).Service;
    }

    [Fact]
    public async Task Auth1_Should_ShowTheImage_AfterTheUserHasLoggedIn()
    {
        ServeAuth1(Auth1Service("login"));
        using var authenticator = CreateAuthenticator();
        var loader = new CanvasImageLoader(authenticator);
        var canvases = CreateNavigator().CurrentView!.Canvases;
        var changes = 0;
        authenticator.AccessChanged += (_, _) => changes++;

        var before = await loader.LoadAsync(canvases);

        before.Images.Should().BeEmpty();
        var restricted = before.Restricted.Should().ContainSingle().Subject;
        restricted.Bounds.Should().Be(new ContentRegion(0, 0, 100, 200));
        restricted.Access.Status.Should().Be(AccessStatus.Denied);
        restricted.Access.Heading.Should().BeEmpty("nothing has failed yet");
        var prompt = restricted.Access.Prompts.Should().ContainSingle().Subject;
        prompt.Label.Single().Value.Should().Be("login at Example");
        prompt.Heading.Single().Value.Should().Be("Please Log In");
        prompt.Note.Single().Value.Should().Be("Account needed");
        prompt.ConfirmLabel.Single().Value.Should().Be("Go");
        _host.Windows.Should().BeEmpty();

        _host.Answer(TokenUrl, """{ "accessToken": "t1", "expiresIn": 3600 }""");
        (await authenticator.SignInAsync(prompt)).IsSignedIn.Should().BeTrue();
        changes.Should().Be(1);
        var after = await loader.LoadAsync(canvases);

        _host.Windows.Should().Equal($"{Login}?origin=https%3A%2F%2Fviewer.example.com");
        after.Restricted.Should().BeEmpty();
        after.Images.Single().Source.Id.Should().Be(Image);
    }

    [Fact]
    public async Task Auth2_Should_ShowTheImage_AfterTheUserHasLoggedIn()
    {
        ServeAuth2();
        _host.Answer(TokenUrl, """{ "type": "AuthAccessToken2", "accessToken": "t1", "expiresIn": 300 }""");
        using var authenticator = CreateAuthenticator();
        var loader = new CanvasImageLoader(authenticator);
        var canvases = CreateNavigator(ProbeService(Auth2Service("active"))).CurrentView!.Canvases;

        var access = (await loader.LoadAsync(canvases)).Restricted.Single().Access;
        access.Heading.Single().Value.Should().Be("Restricted");
        access.Prompts.Single().Label.Select(x => (x.Value, x.Language)).Should().Equal(("Login", "en"), ("Anmelden", "de"));
        await authenticator.SignInAsync(access.Prompts.Single());

        (await loader.LoadAsync(canvases)).Images.Should().ContainSingle();
        _server.Requests.Where(x => x.Token is not null).Should().OnlyContain(x => x.Url == Probe, "the token is for the probe service only");
    }

    [Theory]
    [InlineData("external", 0)]
    [InlineData("kiosk", 1)]
    public async Task PatternsWithoutTheUser_Should_HappenByThemselves(string pattern, int windows)
    {
        ServeAuth1(Auth1Service("login", tokenUrl: TokenUrl + "/other"), Auth1Service(pattern));
        ServeProbe();
        _host.Answer(TokenUrl, """{ "accessToken": "t1" }""");

        using var auth1 = CreateAuthenticator();
        (await auth1.GetDocumentAsync(InfoUrl)).Access.Status.Should().Be(AccessStatus.Granted);
        _host.Windows.Should().HaveCount(windows);

        using var auth2 = CreateAuthenticator();
        var probe = Services(ProbeService(Auth2Service("active", tokenUrl: TokenUrl + "/other"), Auth2Service(pattern)));
        (await auth2.CheckAccessAsync(Image, probe)).Status.Should().Be(AccessStatus.Granted);
        _host.Windows.Should().HaveCount(windows * 2);

        void ServeProbe() => _server.Responses[Probe] = Accepting("t1", (200, ProbeResult(200)), (200, ProbeResult(401)));
    }

    [Fact]
    public async Task FailedKiosk_Should_NotBeRepeatedForEveryImage()
    {
        ServeAuth1(Auth1Service("kiosk"), Auth1Service("login", tokenUrl: TokenUrl + "/other"), Auth1Service("clickthrough", tokenUrl: TokenUrl + "/third"));
        _host.Answer(TokenUrl, """{ "error": "missingCredentials" }""");
        using var authenticator = CreateAuthenticator();

        var results = await Task.WhenAll(authenticator.GetDocumentAsync(InfoUrl), authenticator.GetDocumentAsync(InfoUrl), authenticator.GetDocumentAsync(InfoUrl));

        _host.Windows.Should().ContainSingle();
        results.Should().OnlyContain(x => x.Content == null && x.Access.Status == AccessStatus.Denied);
        results[0].Access.Prompts.Select(x => x.Label.Single().Value).Should().Equal("clickthrough at Example", "login at Example");

        authenticator.Refresh();
        await authenticator.GetDocumentAsync(InfoUrl);
        _host.Windows.Should().HaveCount(2);
    }

    [Fact]
    public async Task Auth1_Should_ReportALesserVersionAsReduced()
    {
        // What a client sees after the redirect to the version for the public.
        _server.Responses[InfoUrl] = Accepting("t1", (200, Info(Image, Auth1Service("login"))), (200, Info(LesserImage, Auth1Service("login"))));
        _host.Answer(TokenUrl, """{ "accessToken": "t1" }""");
        using var authenticator = CreateAuthenticator();
        var loader = new CanvasImageLoader(authenticator);
        var canvases = CreateNavigator().CurrentView!.Canvases;

        var before = await loader.LoadAsync(canvases);
        before.Images.Single().Source.Id.Should().Be(LesserImage);
        var access = before.Restricted.Single().Access;
        access.Status.Should().Be(AccessStatus.Reduced);

        await authenticator.SignInAsync(access.Prompts.Single());
        var after = await loader.LoadAsync(canvases);
        after.Images.Single().Source.Id.Should().Be(Image);
        after.Restricted.Should().BeEmpty();
    }

    [Fact]
    public async Task Auth2_Should_ShowTheFirstUsableSubstitute()
    {
        ServeAuth2($$"""
                     , "heading": { "en": ["Members only"] },
                     "substitute": [
                       { "id": "https://images.example.org/v.mp4", "type": "Video" },
                       { "id": "https://images.example.org/gone.jpg", "type": "Image", "service": [{ "id": "https://images.example.org/gone", "type": "ImageService2", "profile": "level2" }] },
                       { "id": "https://images.example.org/s.jpg", "type": "Image", "label": { "en": ["Small"] }, "service": [{ "id": "{{LesserImage}}", "type": "ImageService2", "profile": "level2" }] }
                     ]
                     """);
        _server.Responses[LesserImage + "/info.json"] = _ => (200, Info(LesserImage));
        using var authenticator = CreateAuthenticator();

        var result = await new CanvasImageLoader(authenticator).LoadAsync(CreateNavigator(ProbeService(Auth2Service("active"))).CurrentView!.Canvases);

        result.Images.Single().Source.Id.Should().Be(LesserImage);
        var access = result.Restricted.Single().Access;
        access.Status.Should().Be(AccessStatus.Reduced);
        access.Heading.Single().Value.Should().Be("Members only");
        access.Prompts.Should().ContainSingle();
        access.Substitutes[2].Label.Single().Value.Should().Be("Small");
    }

    [Fact]
    public async Task Auth2_Should_FollowTheLocation()
    {
        _server.Responses[Probe] = _ => (200, ProbeResult(302, $$""", "location": { "id": "{{LesserImage}}", "type": "ImageService2" }"""));
        _server.Responses[LesserImage + "/info.json"] = _ => (200, Info(LesserImage));
        using var authenticator = CreateAuthenticator();

        var result = await new CanvasImageLoader(authenticator).LoadAsync(CreateNavigator(ProbeService(Auth2Service("active"))).CurrentView!.Canvases);

        result.Images.Single().Source.Id.Should().Be(LesserImage);
        result.Restricted.Should().BeEmpty();
    }

    [Fact]
    public async Task Auth2_Should_BeFoundInInfoJson()
    {
        ServeAuth2();
        _server.Responses[InfoUrl] = _ => (200, Info(Image, ProbeService(Auth2Service("active")), Auth1Service("login")));
        using var authenticator = CreateAuthenticator();

        var result = await new CanvasImageLoader(authenticator).LoadAsync(CreateNavigator().CurrentView!.Canvases);

        result.Images.Should().BeEmpty();
        result.Restricted.Single().Access.Prompts.Should().ContainSingle("2.0 is preferred over 1.0").Which.Label.First().Value.Should().Be("Login");
    }

    [Fact]
    public async Task CompleteEmbeddedService_Should_StillBeChecked_WithAuth1()
    {
        ServeAuth1(Auth1Service("login"));
        using var authenticator = CreateAuthenticator();

        var result = await new CanvasImageLoader(authenticator).LoadAsync(CreateNavigator("", Info(Image, Auth1Service("login"))).CurrentView!.Canvases);

        result.Restricted.Should().ContainSingle();
    }

    [Fact]
    public async Task UnprotectedImages_Should_NotBeLoadedAgain_AfterSigningIn()
    {
        _server.Responses[InfoUrl] = _ => (200, Info());
        using var authenticator = CreateAuthenticator();
        var loader = new CanvasImageLoader(authenticator);
        var canvases = CreateNavigator().CurrentView!.Canvases;

        var first = await loader.LoadAsync(canvases);
        authenticator.Refresh();
        var second = await loader.LoadAsync(canvases);

        first.Restricted.Should().BeEmpty();
        second.Images[0].Source.Should().BeSameAs(first.Images[0].Source);
    }

    [Fact]
    public async Task ExpiredToken_Should_BeRenewedWithoutTheUser()
    {
        ServeAuth1(Auth1Service("login"));
        _host.Answer(TokenUrl, """{ "accessToken": "t0", "expiresIn": 0 }""");
        using var authenticator = CreateAuthenticator();
        var prompt = (await authenticator.GetDocumentAsync(InfoUrl)).Access.Prompts.Single();
        await authenticator.SignInAsync(prompt);

        _host.Answer(TokenUrl, """{ "accessToken": "t1", "expiresIn": 3600 }""");
        var renewed = await authenticator.GetDocumentAsync(InfoUrl);

        renewed.Access.Status.Should().Be(AccessStatus.Granted);
        _host.Windows.Should().ContainSingle();
    }

    [Fact]
    public async Task ExpiredToken_Should_LeadToTheUser_WhenItCantBeRenewed()
    {
        ServeAuth1(Auth1Service("login"));
        _host.Answer(TokenUrl, """{ "accessToken": "t0", "expiresIn": 0 }""");
        using var authenticator = CreateAuthenticator();
        await authenticator.SignInAsync((await authenticator.GetDocumentAsync(InfoUrl)).Access.Prompts.Single());

        _host.Answer(TokenUrl, """{ "error": "invalidCredentials" }""");
        var result = await authenticator.GetDocumentAsync(InfoUrl);

        result.Access.Prompts.Should().ContainSingle();
        authenticator.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task RejectedToken_Should_BeRenewedOnlyWhenItIsOld()
    {
        ServeAuth1(Auth1Service("login"));
        foreach (var (renewAfter, requests) in new[] { (TimeSpan.FromMinutes(1), 1), (TimeSpan.Zero, 2) })
        {
            _host.TokenRequests.Clear();
            _host.Answer(TokenUrl, """{ "accessToken": "useless", "expiresIn": 3600 }""");
            using var authenticator = CreateAuthenticator(new AuthenticationOptions { RenewRejectedTokensAfter = renewAfter });
            await authenticator.SignInAsync((await authenticator.GetDocumentAsync(InfoUrl)).Access.Prompts.Single());

            var result = await authenticator.GetDocumentAsync(InfoUrl);

            _host.TokenRequests.Should().HaveCount(requests);
            result.Access.Status.Should().Be(AccessStatus.Denied);
            result.Access.Heading.Single().Value.Should().Be("Failed");
            result.Access.Note.Single().Value.Should().Be("Ask Bob");
        }
    }

    [Fact]
    public async Task RejectedToken_Should_NotHideTheVersionForThePublic()
    {
        var lesser = (200, Info(LesserImage, Auth1Service("login")));
        _server.Responses[InfoUrl] = x => x is null ? lesser : (401, Info(Image, Auth1Service("login")));
        _host.Answer(TokenUrl, """{ "accessToken": "useless" }""");
        using var authenticator = CreateAuthenticator();
        await authenticator.SignInAsync((await authenticator.GetDocumentAsync(InfoUrl)).Access.Prompts.Single());

        var result = await authenticator.GetDocumentAsync(InfoUrl);

        result.Access.Status.Should().Be(AccessStatus.Reduced);
        result.Content.Should().Contain(LesserImage);
    }

    [Theory]
    [InlineData("""{ "type": "AuthAccessTokenError2", "profile": "missingAspect", "heading": { "en": ["Unauthorized"] } }""", "missingAspect", "Unauthorized")]
    [InlineData("""{ "type": "AuthAccessTokenError2", "profile": "unavailable" }""", "unavailable", "No token")]
    [InlineData("<html>", null, "No token")]
    [InlineData(null, null, "No token")]
    public async Task SignInAsync_Should_ReportWhyThereIsNoToken(string? message, string? error, string heading)
    {
        ServeAuth2();
        if (message is not null) _host.Answer(TokenUrl, message);
        using var authenticator = CreateAuthenticator(new AuthenticationOptions { TokenTimeout = TimeSpan.FromMilliseconds(50) });
        var access = await authenticator.CheckAccessAsync(Image, Services(ProbeService(Auth2Service("active"))));

        var result = await authenticator.SignInAsync(access.Prompts.Single());

        result.IsSignedIn.Should().BeFalse();
        result.Error.Should().Be(error);
        result.Heading.Single().Value.Should().Be(heading);
        authenticator.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task SignOutAsync_Should_ForgetTheTokenAndOpenTheLogoutPage()
    {
        ServeAuth2();
        _host.Answer(TokenUrl, """{ "accessToken": "t1" }""");
        using var authenticator = CreateAuthenticator();
        var loader = new CanvasImageLoader(authenticator);
        var canvases = CreateNavigator(ProbeService(Auth2Service("active"))).CurrentView!.Canvases;
        await authenticator.SignInAsync((await loader.LoadAsync(canvases)).Restricted.Single().Access.Prompts.Single());
        (await loader.LoadAsync(canvases)).Images.Should().ContainSingle();

        var session = authenticator.Sessions.Should().ContainSingle().Subject;
        session.LogoutLabel.Single().Value.Should().Be("Log out");
        await authenticator.SignOutAsync(session);

        authenticator.Sessions.Should().BeEmpty();
        _host.Windows[^1].Should().Be(Logout);
        (await loader.LoadAsync(canvases)).Images.Should().BeEmpty();
    }

    [Fact]
    public async Task AccessTokenHandler_Should_AddAuth1TokensToImagesOfTheResource()
    {
        ServeAuth1(Auth1Service("login"));
        _host.Answer(TokenUrl, """{ "accessToken": "t1", "expiresIn": 3600 }""");
        using var authenticator = CreateAuthenticator();
        await authenticator.SignInAsync((await authenticator.GetDocumentAsync(InfoUrl)).Access.Prompts.Single());
        _server.Requests.Clear();
        using var images = new HttpClient(new AccessTokenHandler(authenticator, _server));

        string[] urls = [Image + "/0,0,512,512/512,/0/default.jpg", "https://images.example.org/iiif/2/full/max/0/default.jpg", "http://images.example.org/iiif/1/full/max/0/default.jpg"];
        foreach (var url in urls) (await images.GetAsync(url)).Dispose();

        _server.Requests.Select(x => x.Token).Should().Equal(["t1", null, null], "another image isn't known to need it, and http isn't secure");
    }

    [Theory]
    [InlineData("https://images.example.org/1", true)]
    [InlineData("https://auth.example.org/1", true)]
    [InlineData("https://example.org/1", true)]
    [InlineData("http://auth.example.org/1", false)]
    [InlineData("https://evil.example/1", false)]
    [InlineData("https://notexample.org/1", false)]
    [InlineData("https://org/1", false)]
    public async Task Auth1Token_Should_StayInItsDomain(string image, bool expected)
    {
        var url = image + "/info.json";
        _server.Responses[url] = _ => (401, Info(image, Auth1Service("external")));
        _host.Answer(TokenUrl, """{ "accessToken": "t1" }""");
        using var authenticator = CreateAuthenticator();

        await authenticator.GetDocumentAsync(url);

        _host.TokenRequests.Should().ContainSingle();
        _server.Requests.Any(x => x.Token == "t1").Should().Be(expected);
    }

    [Theory]
    [InlineData("auth.bl.uk", "images.bl.uk", true)]
    [InlineData("auth.example.ac.uk", "images.example.ac.uk", true)]
    [InlineData("one.ac.uk", "two.ac.uk", false)]
    [InlineData("one.github.io", "two.github.io", false)]
    [InlineData("127.0.0.1", "10.0.0.1", false)]
    public void CanSendToken_Should_TellSharedSuffixesFromDomains(string tokenHost, string imageHost, bool expected)
    {
        var canSend = new AuthenticationOptions().CanSendToken;

        canSend(new Uri($"https://{tokenHost}/token"), new Uri($"https://{imageHost}/1")).Should().Be(expected);
        canSend(new Uri($"https://{imageHost}/token"), new Uri($"https://{tokenHost}/1")).Should().Be(expected);
    }

    [Theory]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("login")]
    public async Task ServicesWithUnsafeUrls_Should_BeIgnored(string url)
    {
        ServeAuth1(Auth1Service("kiosk", url), Auth1Service("login", url));
        using var authenticator = CreateAuthenticator();

        (await authenticator.GetDocumentAsync(InfoUrl)).Access.Prompts.Should().BeEmpty();
        _host.Windows.Should().BeEmpty();
    }

    [Fact]
    public async Task GetDocumentAsync_Should_LoadRestrictedManifests()
    {
        const string url = "https://images.example.org/manifest?v=3";
        var manifest = $$"""{ "@context": "http://iiif.io/api/presentation/3/context.json", "id": "https://images.example.org/manifest", "type": "Manifest", "label": { "en": ["m"] }, "service": [{{Auth1Service("login")}}], "items": [] }""";
        _server.Responses[url] = Accepting("t1", (200, manifest), (401, manifest));
        _host.Answer(TokenUrl, """{ "accessToken": "t1" }""");
        using var authenticator = CreateAuthenticator();

        var denied = await authenticator.GetDocumentAsync(url);
        denied.Content.Should().BeNull();
        await authenticator.SignInAsync(denied.Access.Prompts.Single());

        IiifSerializer.DeserializeManifest((await authenticator.GetDocumentAsync(url)).Content!).Label.Single().Value.Should().Be("m");
    }

    [Fact]
    public async Task OtherErrors_Should_ReachTheCaller()
    {
        _server.Responses[Probe] = _ => (200, "<html>");
        using var authenticator = CreateAuthenticator();

        await authenticator.Awaiting(x => x.GetDocumentAsync(InfoUrl)).Should().ThrowAsync<HttpRequestException>();
        await authenticator.Awaiting(x => x.CheckAccessAsync(Image, Services(ProbeService(Auth2Service("active"))))).Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task AccessTokenRequest_Should_RecognizeItsResponse()
    {
        ServeAuth1(Auth1Service("external"));
        _host.Answer(TokenUrl, """{ "accessToken": "t1" }""");
        using var authenticator = CreateAuthenticator();
        await authenticator.GetDocumentAsync(InfoUrl);

        var request = _host.TokenRequests.Single();
        request.Url.Should().Be($"{TokenUrl}?messageId={request.MessageId}&origin=https%3A%2F%2Fviewer.example.com");
        request.JsonUrl.Should().Be(TokenUrl);
        request.IsResponse($$"""{ "messageId": "{{request.MessageId}}", "accessToken": "x" }""").Should().BeTrue();
        request.IsResponse($$"""{ "messageId": "{{request.MessageId}}", "error": "unavailable" }""").Should().BeTrue();
        foreach (var other in new[] { """{ "messageId": "other", "accessToken": "x" }""", "\"text\"", "42", "null", "", "{" }) request.IsResponse(other).Should().BeFalse();
    }

    private sealed class FakeServer : HttpMessageHandler
    {
        /// <summary>Status and body by URL, given the token that was sent.</summary>
        public Dictionary<string, Func<string?, (int Status, string Body)>> Responses { get; } = [];

        public List<(string Url, string? Token)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            var token = request.Headers.Authorization is { Scheme: "Bearer" } header ? header.Parameter : null;
            lock (Requests) Requests.Add((url, token));
            var (status, body) = Responses.TryGetValue(url, out var respond) ? respond(token) : (404, "");
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/ld+json") });
        }
    }

    private sealed class FakeHost : IAuthenticationHost
    {
        private readonly Dictionary<string, string> _answers = [];

        public List<string> Windows { get; } = [];
        public List<AccessTokenRequest> TokenRequests { get; } = [];

        public async Task OpenWindowAsync(string url, CancellationToken cancellationToken = default)
        {
            lock (Windows) Windows.Add(url);
            await Task.Yield();
        }

        // Without an answer, it waits like a page that never posts a message.
        public async Task<string> GetTokenMessageAsync(AccessTokenRequest request, CancellationToken cancellationToken = default)
        {
            lock (TokenRequests) TokenRequests.Add(request);
            if (_answers.TryGetValue(request.Url.Split('?')[0], out var answer)) return answer.StartsWith('{') ? $$"""{ "messageId": "{{request.MessageId}}", {{answer[1..]}}""" : answer;

            await Task.Delay(Timeout.Infinite, cancellationToken);
            return "";
        }

        public void Answer(string tokenUrl, string message)
        {
            _answers[tokenUrl] = message;
        }
    }
}
