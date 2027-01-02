using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.Mcp;
using ModelContextProtocol;

namespace IIIF.Manifests.Serializer.Tests.Mcp;

public sealed class DocumentSourceTests : IDisposable
{
    private readonly string _outside = Directory.CreateTempSubdirectory().FullName;
    private readonly string _folder;

    public DocumentSourceTests()
    {
        _folder = Directory.CreateDirectory(Path.Combine(_outside, "shared")).FullName;
        File.WriteAllText(Path.Combine(_outside, "secret.json"), "{}");
        File.WriteAllText(Path.Combine(_folder, "a.json"), """{"id":"a"}""");
    }

    public void Dispose()
    {
        Directory.Delete(_outside, true);
    }

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("2a00:1450:4001:81b::200e", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.31.0.1", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("255.255.255.255", false)]
    [InlineData("::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("::ffff:192.168.1.1", false)]
    [InlineData("64:ff9b::c0a8:101", false)]
    [InlineData("64:ff9b::808:808", true)]
    [InlineData("2002:c0a8:101::1", false)]
    public void IsPublic_KnowsReservedAddresses(string address, bool expected)
    {
        PublicNetwork.IsPublic(IPAddress.Parse(address)).Should().Be(expected);
    }

    [Theory]
    [InlineData("http://127.0.0.1:9/manifest.json")]
    [InlineData("http://localhost:9/manifest.json")]
    [InlineData("http://[::1]:9/manifest.json")]
    [InlineData("http://2130706433:9/manifest.json")]
    public async Task LoadAsync_PrivateHost_IsRefusedUnlessAllowed(string address)
    {
        using var source = new DocumentSource(new ServerOptions());

        (await Failure(source, address)).Should().Contain("--allow-private-hosts");
    }

    [Fact]
    public async Task LoadAsync_AllowedPrivateHost_IsConnectedTo()
    {
        using var source = new DocumentSource(new ServerOptions(AllowPrivateHosts: true));

        // Nothing listens on this port.
        (await Failure(source, "http://127.0.0.1:9/manifest.json")).Should().StartWith("The address can't be loaded");
    }

    [Theory]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.org/manifest.json")]
    public async Task LoadAsync_OtherSchemes_AreRefused(string address)
    {
        using var source = new DocumentSource(new ServerOptions(_folder));

        (await Failure(source, address)).Should().Contain("http and https");
    }

    [Fact]
    public async Task LoadAsync_TooLargeDownload_IsRefused()
    {
        using var source = new DocumentSource(new ServerOptions(), new FakeServer(_ => new string(' ', DocumentSource.MaxBytes + 1)));

        (await Failure(source, "https://example.org/manifest.json")).Should().Contain("20 MB");
    }

    [Fact]
    public async Task LoadAsync_FailedDownload_GivesTheStatus()
    {
        using var source = new DocumentSource(new ServerOptions(), new FakeServer(_ => null));

        (await Failure(source, "https://example.org/manifest.json")).Should().Contain("404");
    }

    [Fact]
    public async Task LoadAsync_Reuse_OnlyDownloadsAgainWhenAsked()
    {
        var requests = 0;
        using var source = new DocumentSource(new ServerOptions(), new FakeServer(_ => $"{{\"n\":{++requests}}}"));

        (await source.LoadAsync("https://example.org/a", false, default)).Should().Contain("1");
        (await source.LoadAsync("https://example.org/a", true, default)).Should().Contain("1");
        (await source.LoadAsync("https://example.org/a", false, default)).Should().Contain("2");
        (await source.LoadAsync("https://example.org/b", true, default)).Should().Contain("3");
    }

    [Fact]
    public async Task LoadAsync_FileName_ReadsFromTheSharedFolder()
    {
        using var source = new DocumentSource(new ServerOptions(_folder));

        (await source.LoadAsync("a.json", false, default)).Should().Be("""{"id":"a"}""");
        (await source.LoadAsync(Path.Combine(_folder, "a.json"), false, default)).Should().Be("""{"id":"a"}""");
        (await Failure(source, "b.json")).Should().Contain("no file");
    }

    [Fact]
    public async Task LoadAsync_FileNameWithoutSharedFolder_IsRefused()
    {
        using var source = new DocumentSource(new ServerOptions());

        (await Failure(source, Path.Combine(_folder, "a.json"))).Should().Contain("--folder");
    }

    [Theory]
    [InlineData("../secret.json")]
    [InlineData("x/../../secret.json")]
    [InlineData("../shared2/a.json")]
    [InlineData("a.txt")]
    [InlineData("a.json:stream.json")]
    public async Task Files_OutsideTheSharedFolder_AreRefused(string name)
    {
        using var source = new DocumentSource(new ServerOptions(_folder));

        (await Failure(source, name)).Should().Contain("inside the shared folder");
        await source.Awaiting(x => x.SaveAsync(name, "{}", default)).Should().ThrowAsync<McpException>();
    }

    [Fact]
    public async Task Files_BehindALink_AreRefused()
    {
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(_folder, "link"), _outside);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return; // Windows only lets administrators and developers create links.
        }

        using var source = new DocumentSource(new ServerOptions(_folder));

        (await Failure(source, "link/secret.json")).Should().Contain("inside the shared folder");
    }

    [Fact]
    public async Task SaveAsync_ExistingFile_IsNotReplaced()
    {
        using var source = new DocumentSource(new ServerOptions(_folder));

        await source.SaveAsync("new.json", "1", default);
        await source.Awaiting(x => x.SaveAsync("new.json", "2", default)).Should().ThrowAsync<McpException>();

        (await File.ReadAllTextAsync(Path.Combine(_folder, "new.json"))).Should().Be("1");
    }

    [Fact]
    public void Parse_Options_AreReadOrRefused()
    {
        ServerOptions.Parse(["--allow-private-hosts", "--folder", _folder]).Should().Be(new ServerOptions(_folder, true));
        ServerOptions.Parse([]).Should().Be(new ServerOptions());

        foreach (var args in new string[][] { ["--folder"], ["--folder", Path.Combine(_folder, "missing")], ["--other"] })
            args.Invoking(x => ServerOptions.Parse(x)).Should().Throw<ArgumentException>();
    }

    private static async Task<string> Failure(DocumentSource source, string name)
    {
        return (await source.Awaiting(x => x.LoadAsync(name, false, default)).Should().ThrowAsync<McpException>()).Which.Message;
    }
}

internal sealed class FakeServer(Func<Uri, string?> answer) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        return Task.FromResult(answer(request.RequestUri!) is { } text
            ? new HttpResponseMessage { Content = new StringContent(text) }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
