using System.Linq;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Properties.MetadataProperty;
using IIIF.Manifests.Serializer.Validation;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

public class LanguageRoundTripTests
{
    private static JObject Map(string english, string german)
    {
        return new JObject { ["en"] = new JArray(english), ["de"] = new JArray(german) };
    }

    private static JObject Node(string id, string type)
    {
        return new JObject
        {
            ["id"] = id,
            ["type"] = type,
            ["label"] = Map("Book", "Buch"),
            ["summary"] = Map("About it", "Darüber"),
            ["requiredStatement"] = new JObject { ["label"] = Map("Held by", "Bestand von"), ["value"] = Map("A library", "Eine Bibliothek") }
        };
    }

    private static void AssertTexts(JToken? actual, JObject expected)
    {
        foreach (var property in new[] { "label", "summary", "requiredStatement" })
            JToken.DeepEquals(actual![property], expected[property]).Should().BeTrue($"{property} was {actual[property]}");
    }

    [Fact]
    public void Serialize_Should_KeepTheLanguagesOfAManifestItsCanvasesAndItsRanges()
    {
        var json = Node("m", "Manifest");
        json["@context"] = "http://iiif.io/api/presentation/3/context.json";
        var canvas = Node("c", "Canvas");
        canvas["height"] = 200;
        canvas["width"] = 100;
        json["items"] = new JArray(canvas);
        json["structures"] = new JArray(Node("r", "Range"));

        var written = JObject.Parse(IiifSerializer.Serialize(IiifSerializer.DeserializeManifest(json.ToString())));

        AssertTexts(written, json);
        AssertTexts(written["items"]![0], json);
        AssertTexts(written["structures"]![0], json);
    }

    [Fact]
    public void Serialize_Should_KeepTheLanguagesOfACollectionAndItsItems()
    {
        var json = Node("c", "Collection");
        json["@context"] = "http://iiif.io/api/presentation/3/context.json";
        json["items"] = new JArray(
            new JObject { ["id"] = "m", ["type"] = "Manifest", ["label"] = Map("Book", "Buch") },
            new JObject { ["id"] = "c2", ["type"] = "Collection", ["label"] = Map("Book", "Buch") });

        var written = JObject.Parse(IiifSerializer.Serialize(IiifSerializer.DeserializeCollection(json.ToString())));

        AssertTexts(written, json);
        written["items"]!.Should().HaveCount(2).And.OnlyContain(x => JToken.DeepEquals(x["label"], json["label"]));
    }

    [Fact]
    public void Serialize_Should_NotInventMissingLabels()
    {
        var manifest = IiifSerializer.DeserializeManifest(
            """{"@context":"http://iiif.io/api/presentation/3/context.json","id":"m","type":"Manifest","items":[{"id":"c","type":"Canvas","height":2,"width":1}]}""");

        manifest.Label.Should().BeEmpty();
        ((Canvas)manifest.Items.Single()).Label.Should().BeEmpty();
        manifest.HasChanges.Should().BeFalse();
        IiifValidator.ValidateManifest(manifest).Errors.Should().Contain(x => x.RuleId == "manifest-label-required");

        var written = JObject.Parse(IiifSerializer.Serialize(manifest));
        written["label"].Should().BeNull();
        written["items"]![0]!["label"].Should().BeNull();
    }

    [Fact]
    public void Serialize_Should_NotInventTheMissingLabelOfCollections()
    {
        var collection = IiifSerializer.DeserializeCollection(
            """{"@context":"http://iiif.io/api/presentation/3/context.json","id":"c","type":"Collection","items":[{"id":"c2","type":"Collection"}]}""");
        var annotations = IiifSerializer.DeserializeAnnotationCollection("""{"id":"a","type":"AnnotationCollection"}""");

        IiifSerializer.Serialize(collection).Should().NotContain("label");
        IiifSerializer.Serialize(annotations).Should().NotContain("label");
    }

    [Fact]
    public void Serialize_Should_KeepTheLanguagesOfAMetadataLabel()
    {
        var json = Node("m", "Manifest");
        json["@context"] = "http://iiif.io/api/presentation/3/context.json";
        json["metadata"] = new JArray(new JObject { ["label"] = Map("Author", "Autor"), ["value"] = Map("A", "B") });
        var manifest = IiifSerializer.DeserializeManifest(json.ToString());

        manifest.Metadata.Single().Label.Should().Be("Author");
        manifest.Metadata.Single().Labels.Select(x => (x.Value, x.Language)).Should().Equal(("Author", "en"), ("Autor", "de"));
        JToken.DeepEquals(JObject.Parse(IiifSerializer.Serialize(manifest))["metadata"], json["metadata"]).Should().BeTrue();
    }

    [Fact]
    public void Serialize_Should_KeepLanguagesThroughV2()
    {
        var json = Node("m", "Manifest");
        json["@context"] = "http://iiif.io/api/presentation/3/context.json";
        json["metadata"] = new JArray(new JObject { ["label"] = Map("Author", "Autor"), ["value"] = Map("A", "B") });
        json["items"] = new JArray(new JObject { ["id"] = "c", ["type"] = "Canvas", ["label"] = Map("Page", "Seite"), ["height"] = 2, ["width"] = 1 });

        var v2 = IiifSerializer.Serialize(IiifSerializer.DeserializeManifest(json.ToString()), new IiifSerializerOptions(IiifPresentationVersion.V2_1));
        var v3 = JObject.Parse(IiifSerializer.Serialize(IiifSerializer.DeserializeManifest(v2)));

        JObject.Parse(v2)["label"]!.ToString(Newtonsoft.Json.Formatting.None).Should()
            .Be("""[{"@value":"Book","@language":"en"},{"@value":"Buch","@language":"de"}]""");
        foreach (var property in new[] { "label", "summary", "metadata" }) JToken.DeepEquals(v3[property], json[property]).Should().BeTrue(property);
        JToken.DeepEquals(v3["items"]![0]!["label"], Map("Page", "Seite")).Should().BeTrue();
        JToken.DeepEquals(v3["requiredStatement"]!["value"], Map("A library", "Eine Bibliothek")).Should().BeTrue();
    }

    [Theory]
    [InlineData("\"x\"", "x", null)]
    [InlineData("""{"@value":"x","@language":"en"}""", "x", "en")]
    [InlineData("""{"@value":"2020-01-01T00:00:00Z"}""", "2020-01-01T00:00:00Z", null)]
    [InlineData("""[{"@value":"x","@language":"en"},"y"]""", "x", "en")]
    public void DeserializeV2_Should_ReadTextsWithAndWithoutALanguage(string text, string value, string? language)
    {
        var json = """
                   {"@context":"http://iiif.io/api/presentation/2/context.json","@id":"m","@type":"sc:Manifest","label":TEXT,"description":TEXT,
                   "attribution":TEXT,"metadata":[{"label":TEXT,"value":TEXT}],
                   "sequences":[{"@id":"s","@type":"sc:Sequence","canvases":[{"@id":"c","@type":"sc:Canvas","label":TEXT,"height":2,"width":1}]}]}
                   """.Replace("TEXT", text);

        var manifest = IiifSerializer.DeserializeManifest(json);

        new[]
        {
            (manifest.Label.First().Value, manifest.Label.First().Language),
            (manifest.Summary.First().Value, manifest.Summary.First().Language),
            (manifest.RequiredStatement!.Value.First().Value, manifest.RequiredStatement.Value.First().Language),
            (manifest.Metadata.Single().Labels.First().Value, manifest.Metadata.Single().Labels.First().Language),
            (manifest.Metadata.Single().Value.First().Value, manifest.Metadata.Single().Value.First().Language),
            (((Canvas)manifest.Items.Single()).Label.First().Value, ((Canvas)manifest.Items.Single()).Label.First().Language)
        }.Should().OnlyContain(x => x.Value == value && x.Language == language);
    }

    [Fact]
    public void Serialize_Should_KeepTheLanguagesOfAResourceLabel()
    {
        var image = new ImageResource("i", "image/jpeg").SetLabel([new Label("Natural light", "en"), new Label("X"), new Label("Tageslicht", "de")]);
        var manifest = new Manifest("m", new Label("Test"))
            .AddItem(new Canvas("c", new Label("p"), 1, 1).AddAnnotation(new Annotation("a", image, "c")));

        var label = JObject.Parse(IiifSerializer.Serialize(manifest)).SelectToken("items[0].items[0].items[0].body.label")!;

        label.ToString(Newtonsoft.Json.Formatting.None).Should().Be("""{"en":["Natural light"],"none":["X"],"de":["Tageslicht"]}""");
    }

    [Fact]
    public void AddLabel_Should_BeTrackedAndKeepTheFirstLabel()
    {
        var manifest = new Manifest("m", new Label("Test")).AddMetadata(new Metadata("Author", "A"));
        manifest.ClearChanges();

        manifest.Metadata.Single().AddLabel(new Label("Autor", "de"));

        manifest.HasChanges.Should().BeTrue();
        manifest.Metadata.Single().Label.Should().Be("Author");
        manifest.Metadata.Single().Labels.Should().HaveCount(2);
    }
}
