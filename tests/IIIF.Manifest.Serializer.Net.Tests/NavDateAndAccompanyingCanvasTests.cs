using System.Linq;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Validation;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

public class NavDateAndAccompanyingCanvasTests
{
    private const string Context = "http://iiif.io/api/presentation/3/context.json";

    private const string Accompanying =
        """{"id":"score","type":"Canvas","label":{"en":["Score"]},"height":20,"width":10,"items":[{"id":"p","type":"AnnotationPage","items":[{"id":"a","type":"Annotation","motivation":"painting","body":{"id":"score.jpg","type":"Image","format":"image/jpeg","height":20,"width":10},"target":"score"}]}]}""";

    private static readonly string Extras = $$""" "label":{"en":["Label"]},"navDate":"1986-01-02T03:04:05Z","accompanyingCanvas":{{Accompanying}} """;

    // Kept as text, so that the comparison is about what is in the file.
    private static JObject Parse(string json)
    {
        return JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings { DateParseHandling = DateParseHandling.None })!;
    }

    private static void AssertExtras(JToken? actual)
    {
        ((string?)actual!["navDate"]).Should().Be("1986-01-02T03:04:05Z");
        var canvas = actual["accompanyingCanvas"]!;
        ((string?)canvas["id"]).Should().Be("score");
        ((string?)canvas["label"]!["en"]![0]).Should().Be("Score");
        ((string?)canvas["items"]![0]!["items"]![0]!["body"]!["id"]).Should().Be("score.jpg");
    }

    [Fact]
    public void ManifestCanvasAndRange_Should_KeepBoth()
    {
        var json = $$"""
                     {"@context":"{{Context}}","id":"m","type":"Manifest",{{Extras}},
                      "items":[{"id":"c","type":"Canvas","height":2,"width":1,{{Extras}}}],
                      "structures":[{"id":"r","type":"Range",{{Extras}},"items":[{"id":"r2","type":"Range",{{Extras}}}]}]}
                     """;

        var manifest = IiifSerializer.DeserializeManifest(json);
        manifest.HasChanges.Should().BeFalse();
        manifest.NavDate.Should().Be(new DateTime(1986, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        manifest.NavDate!.Value.Kind.Should().Be(DateTimeKind.Utc);

        var written = Parse(IiifSerializer.Serialize(manifest));
        AssertExtras(written);
        AssertExtras(written["items"]![0]);
        AssertExtras(written["structures"]![0]);
        AssertExtras(written["structures"]![0]!["items"]![0]);
    }

    [Fact]
    public void Collection_Should_KeepBoth_AndTheDatesOfItsItems()
    {
        var json = $$"""
                     {"@context":"{{Context}}","id":"c","type":"Collection",{{Extras}},"items":[
                      {"id":"m","type":"Manifest","label":{"en":["Map"]},"navDate":"1987-01-01T00:00:00Z"},
                      {"id":"c2","type":"Collection","label":{"en":["Maps"]},"navDate":"1988-01-01T00:00:00Z"}]}
                     """;

        var written = Parse(IiifSerializer.Serialize(IiifSerializer.DeserializeCollection(json)));

        AssertExtras(written);
        written["items"]!.Select(x => (string?)x["navDate"]).Should().Equal("1987-01-01T00:00:00Z", "1988-01-01T00:00:00Z");
    }

    [Theory]
    [InlineData("1986-01-01T02:00:00+02:00", "1986-01-01T00:00:00Z")]
    [InlineData("1986-01-01T00:00:00.25Z", "1986-01-01T00:00:00.25Z")]
    [InlineData("1986-01-01T00:00:00", "1986-01-01T00:00:00Z")]
    [InlineData("1986-05", "1986-05-01T00:00:00Z")]
    [InlineData("1986", "1986-01-01T00:00:00Z")]
    [InlineData("once upon a time", null)]
    public void NavDate_Should_BeWrittenInUtc(string date, string? expected)
    {
        var manifest = IiifSerializer.DeserializeManifest($$"""{"@context":"{{Context}}","id":"m","type":"Manifest","label":{"en":["Map"]},"navDate":"{{date}}","items":[]}""");

        ((string?)Parse(IiifSerializer.Serialize(manifest))["navDate"]).Should().Be(expected);
    }

    [Fact]
    public void LocalNavDate_Should_BeConvertedToUtc()
    {
        var date = new DateTime(1986, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        var json = IiifSerializer.Serialize(new Manifest("m", new Label("Map")).SetNavDate(date.ToLocalTime()));

        ((string?)Parse(json)["navDate"]).Should().Be("1986-01-02T03:04:05Z");
    }

    [Fact]
    public void TextsThatLookLikeDates_Should_StayAsTheyAre()
    {
        const string date = "1986-01-02T03:04:05+02:00";
        var json = $$"""{"@context":"{{Context}}","id":"m","type":"Manifest","label":{"en":["{{date}}"]},"metadata":[{"label":{"en":["Date"]},"value":{"en":["{{date}}"]} }],"items":[]}""";

        var written = Parse(IiifSerializer.Serialize(IiifSerializer.DeserializeManifest(json)));

        ((string?)written["label"]!["en"]![0]).Should().Be(date);
        ((string?)written["metadata"]![0]!["value"]!["en"]![0]).Should().Be(date);
    }

    [Theory]
    [InlineData(IiifPresentationVersion.V2_0)]
    [InlineData(IiifPresentationVersion.V2_1)]
    public void OlderVersions_Should_KeepTheDateOnly(IiifPresentationVersion version)
    {
        var date = new DateTime(1986, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var canvas = new Canvas("c", new Label("1"), 2, 1).SetNavDate(date).SetAccompanyingCanvas(CreateScore());
        var manifest = new Manifest("m", new Label("Map")).AddItem(canvas).SetNavDate(date).SetAccompanyingCanvas(CreateScore());

        var json = IiifSerializer.Serialize(manifest, new IiifSerializerOptions(version));

        json.Should().NotContain("accompanyingCanvas").And.NotContain("score");
        var opened = IiifSerializer.DeserializeManifest(json);
        opened.NavDate.Should().Be(date);
        ((Canvas)opened.Items.Single()).NavDate.Should().Be(date);
        IiifValidator.ValidateManifest(manifest, new IiifValidationOptions(version)).Errors.Should().Contain(x => x.Path == "$.accompanyingCanvas");
    }

    [Fact]
    public void ChangesInside_Should_BeTracked()
    {
        var manifest = new Manifest("m", new Label("Recording")).SetAccompanyingCanvas(CreateScore());
        manifest.ClearChanges();

        manifest.AccompanyingCanvas!.SetLabel([new Label("Sheet music")]);
        manifest.HasChanges.Should().BeTrue();

        manifest.ClearChanges();
        manifest.SetNavDate(DateTime.UtcNow);
        manifest.HasChanges.Should().BeTrue();
    }

    private static Canvas CreateScore()
    {
        return new Canvas("score", new Label("Score"), 20, 10).AddAnnotation(new Annotation("a", new ImageResource("score.jpg", "image/jpeg"), "score"));
    }
}
