using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using AwesomeAssertions;
using Xunit;

namespace IIIF.Manifests.Serializer.Viewer.Maui.Tests;

public sealed class CookieTests : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly string _url;
    private readonly ConcurrentQueue<(string Path, string? Cookie, string? Authorization)> _requests = [];
    private readonly Jar _jar = new();
    private readonly HttpClient _client;

    public CookieTests()
    {
        using (var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            _url = $"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}";
        }

        _listener.Prefixes.Add(_url + "/");
        _listener.Start();
        _ = ServeAsync();

        _client = new HttpClient(new CookieHandler(_jar, new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false }));
    }

    [Fact]
    public async Task Redirects_Should_GetTheirOwnCookies_AndNoToken()
    {
        _jar.Cookies["/start"] = "a=1";
        _jar.Cookies["/end"] = "b=2";
        using var request = new HttpRequestMessage(HttpMethod.Get, _url + "/start");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "secret");

        using var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        _requests.Should().Equal(("/start", "a=1", "Bearer secret"), ("/middle", null, null), ("/end", "b=2", null));
    }

    [Fact]
    public async Task ReceivedCookies_Should_BeKept()
    {
        using var response = await _client.GetAsync(_url + "/set");

        _jar.Stored.Should().Equal(("/set", "x=1; Path=/"), ("/set", "y=2"));
    }

    [Fact]
    public async Task EndlessRedirects_Should_Stop()
    {
        using var response = await _client.GetAsync(_url + "/loop");

        response.StatusCode.Should().Be(HttpStatusCode.Found);
        _requests.Should().HaveCount(21);
    }

    [Fact]
    public async Task OtherSchemes_Should_NotBeFollowed()
    {
        using var response = await _client.GetAsync(_url + "/file");

        response.StatusCode.Should().Be(HttpStatusCode.Found);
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

    [Fact]
    public void ContainerCookieJar_Should_ReturnWhatItWasGiven()
    {
        var jar = new ContainerCookieJar();

        jar.Store(new Uri("https://example.org/a"), "x=1; Path=/");
        jar.Store(new Uri("https://example.org/a"), "bad name=1; Domain=other.example");

        jar.GetHeader(new Uri("https://example.org/b")).Should().Be("x=1");
        jar.GetHeader(new Uri("https://other.example/")).Should().BeEmpty();
    }

    public void Dispose()
    {
        _client.Dispose();
        _listener.Close();
    }

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            try
            {
                var context = await _listener.GetContextAsync();
                var path = context.Request.Url!.AbsolutePath;
                _requests.Enqueue((path, context.Request.Headers["Cookie"], context.Request.Headers["Authorization"]));
                var target = path switch { "/start" => "/middle", "/middle" => _url + "/end", "/loop" => "/loop", "/file" => "file:///etc/hosts", _ => null };
                if (target is not null)
                {
                    context.Response.StatusCode = 302;
                    context.Response.Headers["Location"] = target;
                }
                else if (path == "/set")
                {
                    context.Response.Headers.Add("Set-Cookie", "x=1; Path=/");
                    context.Response.Headers.Add("Set-Cookie", "y=2");
                }

                context.Response.Close();
            }
            catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                // The server was closed.
            }
        }
    }

    private sealed class Jar : ICookieJar
    {
        public Dictionary<string, string> Cookies { get; } = [];

        public ConcurrentQueue<(string, string)> Stored { get; } = [];

        public string GetHeader(Uri url)
        {
            return Cookies.GetValueOrDefault(url.AbsolutePath, string.Empty);
        }

        public void Store(Uri url, string header)
        {
            Stored.Enqueue((url.AbsolutePath, header));
        }
    }
}
