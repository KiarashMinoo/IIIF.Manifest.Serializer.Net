using System.Linq;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Shared;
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
    public void Deserialize_Should_StillNameResourcesWithoutALabel()
    {
        var manifest = IiifSerializer.DeserializeManifest(
            """{"@context":"http://iiif.io/api/presentation/3/context.json","id":"m","type":"Manifest","items":[{"id":"c","type":"Canvas","height":2,"width":1}]}""");

        manifest.Label.Single().Value.Should().Be("Untitled");
        ((Canvas)manifest.Items.Single()).Label.Single().Value.Should().Be("Untitled");
    }
}
