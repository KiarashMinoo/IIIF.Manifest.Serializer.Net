using System.Collections.Generic;
using System.IO;
using System.IO.Pipelines;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.Mcp;
using IIIF.Manifests.Serializer.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace IIIF.Manifests.Serializer.Tests.Mcp;

/// <summary>Calls the tools as an assistant does, through the protocol.</summary>
public class ManifestToolsTests
{
    private const string Address = "https://example.org/manifest";

    [Fact]
    public async Task Tools_SayThatTheyOnlyRead_AndSavingNeedsAFolder()
    {
        await using (var session = await Session.StartAsync())
        {
            var tools = await session.Client.ListToolsAsync();
            tools.Select(x => x.Name).Should().BeEquivalentTo("validate_manifest", "compare_manifests", "convert_manifest");
            tools.Should().OnlyContain(x => x.ProtocolTool.Annotations!.ReadOnlyHint == true);
            tools.Single(x => x.Name == "convert_manifest").JsonSchema.GetProperty("properties").GetProperty("version").GetRawText()
                .Should().Contain("\"3.0\"").And.Contain("\"2.1\"").And.Contain("\"2.0\"");
        }

        await using (var session = await Session.StartAsync(new ServerOptions(Path.GetTempPath())))
        {
            var tool = (await session.Client.ListToolsAsync()).Single(x => x.Name == "convert_manifest_to_file");
            tool.ProtocolTool.Annotations!.ReadOnlyHint.Should().BeFalse();
        }
    }

    [Fact]
    public async Task Validate_Problems_AreListedWithTheWorstFirst()
    {
        await using var session = await Session.StartAsync();

        var answer = await session.CallAsync("validate_manifest", ("source", """{"@context":"http://iiif.io/api/presentation/3/context.json","id":"https://example.org/m","type":"Manifest","behavior":["nonsense"]}"""));

        answer["valid"]!.GetValue<bool>().Should().BeFalse();
        answer["document"]!["version"]!.GetValue<string>().Should().Be("3.0");
        answer["counts"]!["error"]!.GetValue<int>().Should().Be(1);
        answer["findings"]![0]!["rule"]!.GetValue<string>().Should().Be("manifest-label-required");
        answer["nextOffset"].Should().BeNull();
    }

    [Fact]
    public async Task Validate_Collection_IsSupported()
    {
        await using var session = await Session.StartAsync();

        var json = IiifSerializer.Serialize(new Collection("https://example.org/c", new Label("c")));
        var answer = await session.CallAsync("validate_manifest", ("source", json));

        answer["document"]!["type"]!.GetValue<string>().Should().Be("Collection");
        answer["findings"]![0]!["rule"]!.GetValue<string>().Should().Be("collection-items-empty");
    }

    [Fact]
    public async Task Validate_ManyProblems_ComeInParts()
    {
        var json = IiifSerializer.Serialize(Book(500, canvas => canvas.AddBehavior(new Behavior("nonsense"))));
        await using var session = await Session.StartAsync(answer: _ => json);

        var found = new List<string>();
        var parts = 0;
        for (int? offset = 0; offset is not null; parts++)
        {
            var text = await session.CallTextAsync("validate_manifest", ("source", Address), ("offset", offset));
            text[0].Length.Should().BeLessThan(ManifestTools.MaxAnswer + 1000);
            var answer = JsonNode.Parse(text[0])!;
            found.AddRange(answer["findings"]!.AsArray().Select(x => x!["path"]!.GetValue<string>()));
            offset = answer["nextOffset"]?.GetValue<int>();
        }

        parts.Should().BeGreaterThan(1);
        found.Should().Equal(Enumerable.Range(0, 500).Select(x => $"$.items[{x}].behavior"));
        session.Downloads.Should().Be(1);
    }

    [Theory]
    [InlineData("2.0")]
    [InlineData("2.1")]
    public async Task Convert_LongDocument_ComesInPartsThatFitTogether(string version)
    {
        var json = IiifSerializer.Serialize(Book(200));
        await using var session = await Session.StartAsync(answer: _ => json);

        var converted = new StringBuilder();
        for (int? offset = 0; offset is not null;)
        {
            var text = await session.CallTextAsync("convert_manifest", ("source", Address), ("version", version), ("offset", offset));
            text[1].Length.Should().BeLessThanOrEqualTo(ManifestTools.MaxAnswer);
            converted.Append(text[1]);
            offset = JsonNode.Parse(text[0])!["nextOffset"]?.GetValue<int>();
        }

        IiifPresentationVersionDetector.Detect(converted.ToString()).Should().Be(IiifPresentationVersion.V2_1);
        IiifSerializer.DeserializeManifest(converted.ToString()).Items.Should().HaveCount(200);
        converted.ToString().Should().Contain("صفحه");
        session.Downloads.Should().Be(1);
    }

    [Fact]
    public async Task Convert_To2_ListsWhatIsLost()
    {
        var manifest = Book(1);
        manifest.SetRequiredStatement(new RequiredStatement([new Label("Held by")], [new Description("A library")]));
        await using var session = await Session.StartAsync();

        var lost = (await session.CallAsync("convert_manifest", ("source", IiifSerializer.Serialize(manifest)), ("version", "2.1")))["losses"]!;
        var kept = (await session.CallAsync("convert_manifest", ("source", IiifSerializer.Serialize(Book(1))), ("version", "2.1")))["losses"]!;

        lost["count"]!.GetValue<int>().Should().Be(1);
        lost["examples"]![0]!["path"]!.GetValue<string>().Should().StartWith("$.requiredStatement.label");
        kept["count"]!.GetValue<int>().Should().Be(0);
    }

    [Fact]
    public async Task Compare_SameDocumentInTwoVersions_IsEqual()
    {
        var manifest = Book(3);
        await using var session = await Session.StartAsync();

        var answer = await session.CallAsync("compare_manifests", ("first", IiifSerializer.Serialize(manifest)),
            ("second", IiifSerializer.Serialize(manifest, new IiifSerializerOptions(IiifPresentationVersion.V2_1))));

        answer["equal"]!.GetValue<bool>().Should().BeTrue();
        answer["second"]!["version"]!.GetValue<string>().Should().Be("2.x");
    }

    [Fact]
    public async Task Compare_Changes_AreCountedByKind()
    {
        await using var session = await Session.StartAsync();

        var answer = await session.CallAsync("compare_manifests", ("first", IiifSerializer.Serialize(Book(2))), ("second", IiifSerializer.Serialize(Book(4))));

        answer["equal"]!.GetValue<bool>().Should().BeFalse();
        answer["counts"]!["added"]!.GetValue<int>().Should().Be(2);
        answer["changes"]![0]!["resource"]!.GetValue<string>().Should().Be("https://example.org/canvas/2");
    }

    [Fact]
    public async Task ConvertToFile_SavesTheWholeDocument()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            await using var session = await Session.StartAsync(new ServerOptions(folder));

            var answer = await session.CallAsync("convert_manifest_to_file", ("source", IiifSerializer.Serialize(Book(200))), ("fileName", "book.json"), ("version", "2.1"));

            answer["savedAs"]!.GetValue<string>().Should().Be("book.json");
            IiifSerializer.DeserializeManifest(await File.ReadAllTextAsync(Path.Combine(folder, "book.json"))).Items.Should().HaveCount(200);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData("""{"type":"Annotation"}""", "Only manifests and collections")]
    [InlineData("""{"type":["Manifest"]}""", "can't be read")]
    [InlineData("[]", "isn't a JSON object")]
    [InlineData("{", "can't be read")]
    [InlineData("""{"@context":"http://iiif.io/api/presentation/4/context.json","type":"Manifest"}""", "can't be read")]
    [InlineData(" ", "empty")]
    public async Task Tools_UnusableDocument_ExplainWhy(string source, string reason)
    {
        await using var session = await Session.StartAsync();

        var result = await session.Client.CallToolAsync("validate_manifest", new Dictionary<string, object?> { ["source"] = source });

        result.IsError.Should().BeTrue();
        result.Content.OfType<TextContentBlock>().Single().Text.Should().Contain(reason);
    }

    private static Manifest Book(int pages, Action<Canvas>? change = null)
    {
        var manifest = new Manifest("https://example.org/m", new Label("کتاب"));
        for (var i = 0; i < pages; i++)
        {
            var canvas = new Canvas($"https://example.org/canvas/{i}", new Label($"صفحه {i}"), 1000, 800);
            change?.Invoke(canvas);
            manifest.AddItem(canvas);
        }

        return manifest;
    }

    private sealed class Session : IAsyncDisposable
    {
        private readonly Task _running;
        private readonly McpServer _server;
        private readonly DocumentSource _source;

        private Session(McpServer server, DocumentSource source, McpClient client, Task running)
        {
            (_server, _source, Client, _running) = (server, source, client, running);
        }

        public McpClient Client { get; }

        public int Downloads { get; private set; }

        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            await _server.DisposeAsync();
            await _running;
            _source.Dispose();
        }

        public static async Task<Session> StartAsync(ServerOptions? options = null, Func<Uri, string>? answer = null)
        {
            Session? session = null;
            options ??= new ServerOptions();
            var source = new DocumentSource(options, new FakeServer(uri =>
            {
                session!.Downloads++;
                return answer!(uri);
            }));
            Pipe toServer = new(), toClient = new();
            var server = McpServer.Create(new StreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream()),
                new McpServerOptions { ToolCollection = [.. ManifestTools.Create(source, options)] });
            var running = server.RunAsync();
            var client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()));
            return session = new Session(server, source, client, running);
        }

        public async Task<JsonNode> CallAsync(string tool, params (string Name, object? Value)[] arguments)
        {
            return JsonNode.Parse((await CallTextAsync(tool, arguments))[0])!;
        }

        public async Task<IReadOnlyList<string>> CallTextAsync(string tool, params (string Name, object? Value)[] arguments)
        {
            var result = await Client.CallToolAsync(tool, arguments.ToDictionary(x => x.Name, x => x.Value));
            var text = result.Content.OfType<TextContentBlock>().Select(x => x.Text).ToList();
            result.IsError.Should().NotBe(true, string.Join('\n', text));
            return text;
        }
    }
}
