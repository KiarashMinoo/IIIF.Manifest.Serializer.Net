using System.Linq;
using IIIF.Manifests.Serializer.Nodes;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

/// <summary>
///     Round 22 (SDK_VERSIONING_GUIDE.md): paging and range details that used to be lost on read.
/// </summary>
public class RangeNavigationImportTests
{
    private static Manifest ReadV3(string structures)
    {
        return IiifSerializer.DeserializeManifest($$"""
            {
              "@context": "http://iiif.io/api/presentation/3/context.json", "id": "https://example.org/manifest", "type": "Manifest",
              "label": { "en": ["m"] }, "viewingDirection": "right-to-left", "items": [], "structures": [{{structures}}]
            }
            """);
    }

    [Fact]
    public void V3ViewingDirection_Should_RoundTrip()
    {
        var manifest = ReadV3("""{ "id": "r", "type": "Range", "viewingDirection": "top-to-bottom", "start": { "id": "c2", "type": "Canvas" } }""");
        var json = JObject.Parse(IiifSerializer.Serialize(manifest));

        manifest.ViewingDirection!.Value.Should().Be("right-to-left");
        json["viewingDirection"]!.ToString().Should().Be("right-to-left");
        json["structures"]![0]!["viewingDirection"]!.ToString().Should().Be("top-to-bottom");
        json["structures"]![0]!["start"]!["id"]!.ToString().Should().Be("c2");
        IiifSerializer.DeserializeCollection("""
            { "@context": "http://iiif.io/api/presentation/3/context.json", "id": "c", "type": "Collection", "label": { "en": ["c"] }, "viewingDirection": "right-to-left", "items": [] }
            """).ViewingDirection!.Value.Should().Be("right-to-left");
    }

    [Theory]
    [InlineData("""{ "type": "SpecificResource", "source": "c1", "selector": { "type": "FragmentSelector", "value": "xywh=0,0,750,300" } }""", "c1#xywh=0,0,750,300")]
    [InlineData("""{ "type": "SpecificResource", "source": { "id": "c1", "type": "Canvas" }, "selector": [{ "type": "FragmentSelector", "value": "t=1,2" }] }""", "c1#t=1,2")]
    [InlineData("""{ "type": "SpecificResource", "source": "c1", "selector": { "type": "PointSelector", "t": 5 } }""", "c1")]
    public void V3SpecificResourceInARange_Should_BecomeACanvasReference(string item, string expected)
    {
        var range = ReadV3($$"""{ "id": "r", "type": "Range", "label": { "en": ["r"] }, "items": [{{item}}] }""").Structures.Single();

        range.Items.Should().ContainSingle().Which.Should().BeOfType<CanvasReference>().Which.Id.Should().Be(expected);
    }

    [Fact]
    public void V3Range_Should_KeepAllLabelsAndNotInventOne()
    {
        var manifest = ReadV3("""
            { "id": "r1", "type": "Range", "label": { "en": ["Chapter"], "fr": ["Chapitre"] }, "items": [{ "id": "r2", "type": "Range" }] },
            { "id": "r2", "type": "Range", "items": [{ "id": "c1", "type": "Canvas" }] }
            """);

        manifest.Structures.First().Label.Select(x => x.Language).Should().Equal("en", "fr");
        manifest.Structures.First().Items.Should().ContainSingle().Which.Should().BeOfType<RangeReference>();
        manifest.Structures.Last().Label.Should().BeEmpty();
        JObject.Parse(IiifSerializer.Serialize(manifest))["structures"]![1]!["label"].Should().BeNull();
    }

    [Fact]
    public void V2Members_Should_BeReadInOrder()
    {
        var range = JsonConvert.DeserializeObject<Structure>("""
            {
              "@id": "r", "@type": "sc:Range", "label": "r",
              "members": [
                { "@id": "c1", "@type": "sc:Canvas", "label": "1" },
                { "@id": "r1", "@type": "sc:Range", "label": "1" },
                { "@id": "r2", "@type": "sc:Range", "label": "2", "canvases": ["c2"] }
              ]
            }
            """)!;

        range.Items.Select(x => x.Id).Should().Equal("c1", "r1", "r2");
        range.Items.Select(x => x.GetType()).Should().Equal(typeof(CanvasReference), typeof(RangeReference), typeof(Structure));
        ((Structure)range.Items.Last()).Items.Should().ContainSingle().Which.Id.Should().Be("c2");
    }

#pragma warning disable CS0618 // 2.x output
    [Fact]
    public void V2SequenceViewingHint_Should_MoveToTheManifest()
    {
        var manifest = IiifSerializer.DeserializeManifest("""
            {
              "@context": "http://iiif.io/api/presentation/2/context.json", "@id": "https://example.org/manifest", "@type": "sc:Manifest", "label": "m",
              "sequences": [{ "@id": "s", "@type": "sc:Sequence", "viewingHint": "paged", "canvases": [] }]
            }
            """);

        manifest.ViewingHint!.Value.Should().Be("paged");
        JObject.Parse(IiifSerializer.Serialize(manifest))["behavior"]!.Single().ToString().Should().Be("paged");
    }

    [Theory]
    [InlineData("\"c2\"")]
    [InlineData("""{ "@id": "c2", "@context": "http://iiif.io/api/presentation/2/context.json" }""")]
    public void V2SequenceStartCanvas_Should_BeReadInBothFormsAndWrittenAsAUri(string startCanvas)
    {
        var sequence = JsonConvert.DeserializeObject<Sequence>($$"""{ "@id": "s", "@type": "sc:Sequence", "startCanvas": {{startCanvas}} }""")!;

        sequence.StartCanvas!.Id.Should().Be("c2");
        JObject.Parse(JsonConvert.SerializeObject(sequence))["startCanvas"]!.Type.Should().Be(JTokenType.String);
    }
#pragma warning restore CS0618
}
