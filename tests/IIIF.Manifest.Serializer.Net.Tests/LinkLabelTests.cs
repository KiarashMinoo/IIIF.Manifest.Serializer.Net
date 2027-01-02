using System.Linq;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

public class LinkLabelTests
{
    private const string Map = """{"en":["Book","Volume"],"fr":["Livre"],"none":["B"]}""";
    private const string List = """[{"@value":"Book","@language":"en"},{"@value":"Livre","@language":"fr"},"B"]""";

    private static readonly IiifSerializerOptions V2 = new(IiifPresentationVersion.V2_1);

    private static string? Compact(JToken? token)
    {
        return token?.ToString(Formatting.None);
    }

    [Theory]
    [InlineData("rendering")]
    [InlineData("homepage")]
    [InlineData("seeAlso")]
    public void V3_Should_KeepTheLanguagesOfALinkLabel(string name)
    {
        var json = $$$"""{"@context":"http://iiif.io/api/presentation/3/context.json","id":"m","type":"Manifest","label":{"en":["Test"]},"{{{name}}}":[{"id":"l","type":"Text","label":{{{Map}}}}],"items":[]}""";

        var written = JObject.Parse(IiifSerializer.Serialize(IiifSerializer.DeserializeManifest(json)));

        Compact(written[name]![0]!["label"]).Should().Be(Map);
    }

    [Theory]
    [InlineData("rendering")]
    [InlineData("seeAlso")]
    public void V2_Should_ReadAndWriteTheLanguagesOfALinkLabel(string name)
    {
        var json = $$$"""{"@context":"http://iiif.io/api/presentation/2/context.json","@id":"m","@type":"sc:Manifest","label":"Test","{{{name}}}":{"@id":"l","label":{{{List}}}}}""";

        var written = JObject.Parse(IiifSerializer.Serialize(IiifSerializer.DeserializeManifest(json), V2));

        Compact(written[name]!["label"]).Should().Be(List);
    }

    [Theory]
    [InlineData("rendering")]
    [InlineData("seeAlso")]
    public void V2_Should_KeepAPlainLinkLabelAndNotInventOne(string name)
    {
        var json = $$$"""{"@context":"http://iiif.io/api/presentation/2/context.json","@id":"m","@type":"sc:Manifest","label":"Test","{{{name}}}":[{"@id":"a","label":"Book"},{"@id":"b"}]}""";

        var manifest = IiifSerializer.DeserializeManifest(json);
        var v2 = JObject.Parse(IiifSerializer.Serialize(manifest, V2))[name]!;
        var v3 = JObject.Parse(IiifSerializer.Serialize(manifest))[name]!;

        Compact(v2[0]!["label"]).Should().Be("\"Book\"");
        Compact(v3[0]!["label"]).Should().Be("""{"none":["Book"]}""");
        ((JObject)v2[1]!).ContainsKey("label").Should().BeFalse();
        ((JObject)v3[1]!).ContainsKey("label").Should().BeFalse();
    }

    [Fact]
    public void AddLabel_Should_KeepTheFirstTextAsLabel()
    {
        var homepage = new Homepage("h").AddLabel(new Label("Book", "en")).AddLabel(new Label("Livre", "fr"));
        var rendering = new Rendering("r", "Book").AddLabel(new Label("Livre", "fr"));

        homepage.Label.Should().Be("Book");
        homepage.Labels.Select(x => (x.Value, x.Language)).Should().Equal(("Book", "en"), ("Livre", "fr"));
        rendering.Label.Should().Be("Book");
        rendering.Labels.Select(x => (x.Value, x.Language)).Should().Equal(("Book", null), ("Livre", "fr"));
    }

    [Fact]
    public void SetLabel_Should_ReplaceAllLanguages()
    {
        var seeAlso = new SeeAlso("s").AddLabel(new Label("Book", "en")).AddLabel(new Label("Livre", "fr"));

        seeAlso.SetLabel("New");

        seeAlso.Labels.Select(x => (x.Value, x.Language)).Should().Equal(("New", (string?)null));
    }

    [Fact]
    public void AddLabel_Should_CountAsAChangeOfTheManifest()
    {
        var manifest = new Manifest("m", new Label("Test")).AddRendering(new Rendering("r", "Book"));
        manifest.AcceptChanges();

        manifest.Rendering.Single().AddLabel(new Label("Livre", "fr"));

        manifest.HasChanges.Should().BeTrue();
    }
}
