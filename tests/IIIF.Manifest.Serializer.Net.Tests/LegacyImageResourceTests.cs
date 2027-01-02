using System.Linq;
using IIIF.Manifests.Serializer.Nodes;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

/// <summary>Writes the images of 3.0 documents as 2.x, and reads them back.</summary>
public class LegacyImageResourceTests
{
    private const string First = """{"id":"http://e/1.jpg","type":"Image","format":"image/jpeg","height":10,"width":20,"label":{"en":["Color"]}}""";
    private const string Second = """{"id":"http://e/2.jpg","type":"Image","format":"image/jpeg","label":{"en":["X-Ray"]}}""";

    private static Manifest Read(string body)
    {
        return IiifSerializer.DeserializeManifest($$"""
            {"@context":"http://iiif.io/api/presentation/3/context.json","id":"http://e/m","type":"Manifest","label":{"en":["L"]},"items":[
              {"id":"http://e/c","type":"Canvas","height":10,"width":20,"items":[{"id":"http://e/p","type":"AnnotationPage","items":[
                {"id":"http://e/a","type":"Annotation","motivation":"painting","body":{{body}},"target":"http://e/c"}]}]}]}
            """);
    }

    private static string V2(Manifest manifest)
    {
        return IiifSerializer.Serialize(manifest, new IiifSerializerOptions(IiifPresentationVersion.V2_1));
    }

    private static JToken Resource(string body)
    {
        return JObject.Parse(V2(Read(body))).SelectToken("sequences[0].canvases[0].images[0].resource")!;
    }

    [Theory]
    [InlineData($$"""{"type":"Choice","items":[{{First}},{{Second}}]}""")]
    [InlineData($$"""{"type":"Choice","items":[{{First}},{"type":"SpecificResource","source":{{Second}},"selector":{"type":"ImageApiSelector","rotation":"90"} }]}""")]
    [InlineData($$"""{"type":"SpecificResource","id":"http://e/s","source":{{First}},"selector":{"type":"ImageApiSelector","region":"1,2,3,4"} }""")]
    [InlineData($$"""{"type":"SpecificResource","source":{{First}},"styleClass":"rotated"}""")]
    [InlineData($$"""{"type":"SpecificResource","source":{{First}},"selector":{"type":"SvgSelector","value":"<svg/>"} }""")]
    [InlineData($$"""{"type":"SpecificResource","source":{{First}},"selector":{"type":"PointSelector","x":1,"y":2} }""")]
    [InlineData($$"""{"type":"SpecificResource","source":{{First}},"selector":{"type":"OtherSelector","id":"http://e/o","more":1} }""")]
    [InlineData($$"""
                {"type":"SpecificResource","source":{{First}},"creator":"http://e/me",
                 "selector":[{"type":"FragmentSelector","conformsTo":"http://www.w3.org/TR/media-frags/","value":"xywh=1,2,3,4"},{"type":"SvgSelector","value":"<svg/>"}]}
                """)]
    [InlineData("""{"type":"SpecificResource","source":"http://e/service","selector":{"type":"ImageApiSelector","region":"1,2,3,4"}}""")]
    [InlineData($$"""{"type":"SpecificResource","source":{"type":"Choice","items":[{{First}},{{Second}}]},"styleClass":"rotated"}""")]
    public void Body_WrittenAs2xAndReadBack_IsTheSame(string body)
    {
        var manifest = Read(body);

        var back = IiifSerializer.DeserializeManifest(V2(manifest));

        var written = JObject.Parse(IiifSerializer.Serialize(back)).SelectToken("items[0].items[0].items[0].body")!;
        JToken.DeepEquals(Sorted(written), Sorted(JToken.Parse(body))).Should().BeTrue(written.ToString());
        manifest.HasChanges.Should().BeFalse();
    }

    [Fact]
    public void Choice_IsWrittenAsOaChoice()
    {
        var resource = Resource($$"""{"type":"Choice","items":[{{First}},{{Second}}]}""");

        ((string?)resource["@type"]).Should().Be("oa:Choice");
        ((string?)resource.SelectToken("default.@id")).Should().Be("http://e/1.jpg");
        ((string?)resource.SelectToken("default.@type")).Should().Be("dctypes:Image");
        resource["item"]!.Select(x => (string?)x["@id"]).Should().Equal("http://e/2.jpg");
        resource["type"].Should().BeNull();
        resource["items"].Should().BeNull();
        resource["@id"].Should().BeNull();
    }

    [Fact]
    public void Choice_WithOneItem_IsWrittenAsThatImage()
    {
        var resource = Resource($$"""{"type":"Choice","items":[{{First}}]}""");

        ((string?)resource["@type"]).Should().Be("dctypes:Image");
        ((string?)resource["@id"]).Should().Be("http://e/1.jpg");
    }

    [Fact]
    public void PartOfAnImage_IsWrittenAsOaSpecificResource()
    {
        var resource = Resource($$"""{"type":"SpecificResource","id":"http://e/s","source":{{First}},"selector":{"type":"ImageApiSelector","region":"1,2,3,4"} }""");

        ((string?)resource["@type"]).Should().Be("oa:SpecificResource");
        ((string?)resource["@id"]).Should().Be("http://e/s");
        ((string?)resource.SelectToken("full.@id")).Should().Be("http://e/1.jpg");
        JToken.DeepEquals(resource["selector"], JObject.Parse(
            """{"@context":"http://iiif.io/api/annex/openannotation/context.json","@type":"iiif:ImageApiSelector","region":"1,2,3,4"}""")).Should().BeTrue();
    }

    [Fact]
    public void SvgSelector_IsWrittenAsEmbeddedText()
    {
        var resource = Resource($$"""{"type":"SpecificResource","source":{{First}},"selector":{"type":"SvgSelector","value":"<svg/>"} }""");

        JToken.DeepEquals(resource["selector"], JObject.Parse("""{"@type":["oa:SvgSelector","cnt:ContentAsText"],"chars":"<svg/>"}""")).Should().BeTrue();
    }

    [Theory]
    [InlineData("""{"type":"Choice","items":[{"id":"http://e/1.mp3","type":"Sound","format":"audio/mp3"},{"id":"http://e/2.flac","type":"Sound","format":"audio/flac"}]}""")]
    [InlineData("""{"type":"SpecificResource","source":{"type":"TextualBody","value":"x"},"styleClass":"red"}""")]
    public void OtherBody_IsNoImage(string body)
    {
        Read(body).Items.OfType<Canvas>().Single().Images.Should().BeEmpty();
    }

    private static JToken Sorted(JToken token)
    {
        return token switch
        {
            JObject obj => new JObject(obj.Properties().OrderBy(x => x.Name, System.StringComparer.Ordinal).Select(x => new JProperty(x.Name, Sorted(x.Value)))),
            JArray array => new JArray(array.Select(Sorted)),
            _ => token
        };
    }
}
