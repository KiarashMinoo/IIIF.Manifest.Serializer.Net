using System.Linq;
using IIIF.Manifests.Serializer.Helpers;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Textual.Resource;
using IIIF.Manifests.Serializer.Viewer;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

/// <summary>
///     Several motivations on one annotation, and the properties that say who or what made it.
/// </summary>
public class AnnotationMetadataTests
{
    private const string TextBody = """{"type":"TextualBody","value":"A ship"}""";

    private const string Provenance = """
        "creator":{"id":"https://example.org/people/1","type":"Person"},
        "created":"2027-01-01T00:00:00Z",
        "generator":["https://example.org/model"],
        "generated":"2027-01-01T10:00:00.50+04:00",
        "modified":"2027-01-02T00:00:00Z",
        "audience":{"id":"https://example.org/readers","type":"Audience"},
        "rights":"https://creativecommons.org/licenses/by/4.0/",
        "canonical":"urn:uuid:1",
        "via":"https://example.org/original"
        """;

    [Fact]
    public void Motivation_ArrayInJson_RoundTripsInOrder()
    {
        var json = ManifestJson(TextBody, """["commenting","tagging"]""");

        var manifest = IiifSerializer.DeserializeManifest(json);

        var annotation = GetAnnotation(manifest);
        annotation.Motivations.Should().Equal("commenting", "tagging");
        annotation.Motivation.Should().Be("commenting");
        manifest.HasChanges.Should().BeFalse();
        WrittenAnnotation(manifest)["motivation"]!.ToString(Formatting.None).Should().Be("""["commenting","tagging"]""");
    }

    [Theory]
    [InlineData("\"tagging\"", "tagging")]
    [InlineData("[\"tagging\"]", "tagging")]
    [InlineData("[]", "painting")]
    public void Motivation_OneOrNoneInJson_IsWrittenAsString(string motivation, string expected)
    {
        var manifest = IiifSerializer.DeserializeManifest(ManifestJson(TextBody, motivation));

        GetAnnotation(manifest).Motivations.Should().Equal(expected);
        WrittenAnnotation(manifest)["motivation"]!.Should().BeOfType<JValue>().Which.Value.Should().Be(expected);
    }

    [Fact]
    public void SetMotivation_AfterAddMotivation_ReplacesAll()
    {
        var annotation = new Annotation("https://example.org/a", new TextualBody("A ship"), "https://example.org/c")
            .SetMotivation("commenting").AddMotivation("tagging");
        annotation.Motivations.Should().Equal("commenting", "tagging");

        annotation.SetMotivation("describing");

        annotation.Motivations.Should().Equal("describing");
    }

    [Fact]
    public void Motivations_PlainJsonConvert_RoundTrips()
    {
        var annotation = new Annotation("https://example.org/a", new TextualBody("A ship"), "https://example.org/c")
            .SetMotivation("commenting").AddMotivation("tagging");

        var read = JsonConvert.DeserializeObject<Annotation>(JsonConvert.SerializeObject(annotation));

        read!.Motivations.Should().Equal("commenting", "tagging");
    }

    [Fact]
    public void GetPaintedImages_PaintingIsSecondMotivation_FindsImage()
    {
        var manifest = IiifSerializer.DeserializeManifest(ManifestJson(
            """{"id":"https://example.org/i.jpg","type":"Image","format":"image/jpeg","height":10,"width":10}""", """["tagging","painting"]"""));

        manifest.Items.OfType<Canvas>().Single().GetPaintedImages().Should().ContainSingle();
    }

    [Fact]
    public void Provenance_OnAnnotation_RoundTrips()
    {
        var manifest = IiifSerializer.DeserializeManifest(ManifestJson(TextBody, "\"commenting\"", Provenance + ","));

        GetAnnotation(manifest).GetAdditionalProperty<Annotation, JToken>("creator")!["type"]!.ToString().Should().Be("Person");
        ShouldContainProvenance(WrittenAnnotation(manifest));
    }

    [Theory]
    [InlineData("\"type\":\"TextualBody\",\"value\":\"A ship\"")]
    [InlineData("\"type\":\"SpecificResource\",\"source\":{\"id\":\"https://example.org/term\",\"type\":\"Text\"}")]
    [InlineData("\"type\":\"Choice\",\"items\":[{\"type\":\"TextualBody\",\"value\":\"A ship\"}]")]
    [InlineData("\"type\":\"Image\",\"id\":\"https://example.org/i.jpg\",\"format\":\"image/jpeg\"")]
    [InlineData("\"type\":\"Dataset\",\"id\":\"https://example.org/data\"")]
    public void ProvenanceAndPurpose_OnBody_RoundTrip(string body)
    {
        var json = ManifestJson("{" + body + ",\"purpose\":\"tagging\"," + Provenance + "}", "\"commenting\"");

        var written = WrittenAnnotation(IiifSerializer.DeserializeManifest(json))["body"]!;

        written["purpose"]!.ToString().Should().Be("tagging");
        ShouldContainProvenance(written);
    }

    private static void ShouldContainProvenance(JToken written)
    {
        foreach (var property in Parse("{" + Provenance + "}").Properties())
        {
            var value = written[property.Name];
            value.Should().NotBeNull(property.Name);
            value!.ToString(Formatting.None).Should().Be(property.Value.ToString(Formatting.None), property.Name);
        }
    }

    private static Annotation GetAnnotation(Manifest manifest)
    {
        return manifest.Items.OfType<Canvas>().Single().Items.OfType<AnnotationPage>().Single().Items.OfType<Annotation>().Single();
    }

    private static JToken WrittenAnnotation(Manifest manifest)
    {
        return Parse(IiifSerializer.Serialize(manifest))["items"]![0]!["items"]![0]!["items"]![0]!;
    }

    // Dates stay text, so that a change in how they are written shows.
    private static JObject Parse(string json)
    {
        return JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings { DateParseHandling = DateParseHandling.None })!;
    }

    private static string ManifestJson(string body, string motivation, string properties = "")
    {
        return $$"""
            {"@context":"http://iiif.io/api/presentation/3/context.json","id":"https://example.org/m","type":"Manifest","label":{"en":["Test"]},
             "items":[{"id":"https://example.org/c","type":"Canvas","height":10,"width":10,
              "items":[{"id":"https://example.org/p","type":"AnnotationPage","items":[
               {"id":"https://example.org/a","type":"Annotation","motivation":{{motivation}},{{properties}}"body":{{body}},"target":"https://example.org/c"} ]}]}]}
            """;
    }
}
