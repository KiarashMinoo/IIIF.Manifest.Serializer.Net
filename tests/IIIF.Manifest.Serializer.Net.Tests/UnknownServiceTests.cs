using System.Linq;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Properties.Services.Auth2;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

public class UnknownServiceTests
{
    // "width" and "sizes" have another meaning in an Image API service, so neither can be read as one.
    private const string Unprefixed = """{"id":"https://example.org/a","type":"Printer","width":"big","since":"2020-01-01T00:00:00Z"}""";
    private const string Prefixed = """{"@context":"https://example.org/context","@id":"https://example.org/b","@type":"Scanner","profile":"p","sizes":"all"}""";

    private static string Compact(JToken? token)
    {
        return token!.ToString(Newtonsoft.Json.Formatting.None);
    }

    [Fact]
    public void V3_Should_KeepUnknownServicesWhereverTheyAre()
    {
        var json = $$$$"""
                     {"@context":"http://iiif.io/api/presentation/3/context.json","id":"m","type":"Manifest","label":{"en":["Test"]},
                      "service":[{{{{Unprefixed}}}},{{{{Prefixed}}}}],"services":[{{{{Prefixed}}}}],
                      "items":[{"id":"c","type":"Canvas","height":1,"width":1,"items":[{"id":"p","type":"AnnotationPage","items":[
                        {"id":"a","type":"Annotation","motivation":"painting","target":"c","body":{"id":"i","type":"Image","format":"image/jpeg","service":[{{{{Prefixed}}}}]}}]}]}]}
                     """;

        var manifest = IiifSerializer.DeserializeManifest(json);
        var written = JObject.Parse(IiifSerializer.Serialize(manifest).Replace("2020-01-01T00:00:00Z", "date"));

        Compact(written["service"]).Should().Be($"[{Unprefixed.Replace("2020-01-01T00:00:00Z", "date")},{Prefixed}]");
        Compact(written["services"]).Should().Be($"[{Prefixed}]");
        Compact(written.SelectToken("items[0].items[0].items[0].body.service")).Should().Be($"[{Prefixed}]");
    }

    [Fact]
    public void V2_Should_ReadAndKeepAnUnknownService()
    {
        var json = $$$"""{"@context":"http://iiif.io/api/presentation/2/context.json","@id":"m","@type":"sc:Manifest","label":"Test","service":{{{Prefixed}}}}""";

        var manifest = IiifSerializer.DeserializeManifest(json);
        var written = JObject.Parse(IiifSerializer.Serialize(manifest, new IiifSerializerOptions(IiifPresentationVersion.V2_1)));

        Compact(written["service"]).Should().Be(Prefixed);
        var service = manifest.Service.Single().Should().BeOfType<UnknownService>().Subject;
        (service.Id, service.Type, service.Profile).Should().Be(("https://example.org/b", "Scanner", "p"));
    }

    [Fact]
    public void Serialize_Should_KeepAnUnknownServiceInsideAnotherService()
    {
        var manifest = new Manifest("m", new Label("Test"))
            .AddService(new AuthProbeService2("https://example.org/probe", [new UnknownService(JObject.Parse(Prefixed))]));

        var written = JObject.Parse(IiifSerializer.Serialize(manifest));

        Compact(written.SelectToken("service[0].service")).Should().Contain(Prefixed);
    }

    [Fact]
    public void ToJson_Should_ReturnACopy()
    {
        var service = new UnknownService(JObject.Parse("""{"profile":{"a":1}}"""));

        service.ToJson()["id"] = "changed";

        service.Id.Should().BeNull();
        service.Type.Should().BeNull();
        service.Profile.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""{"id":"https://example.org/a","type":"Printer","color":"red"}""")]
    [InlineData("""{"@context":"https://example.org/context","id":"https://example.org/b","profile":"https://example.org/printer"}""")]
    public void Serialize_Should_NotTurnAnUnknownServiceIntoAnImageService(string service)
    {
        var json = $$$"""
                     {"@context":"http://iiif.io/api/presentation/3/context.json","id":"m","type":"Manifest","label":{"en":["Test"]},"service":[{{{service}}}],
                      "items":[{"id":"c","type":"Canvas","height":1,"width":1,"items":[{"id":"p","type":"AnnotationPage","items":[
                        {"id":"a","type":"Annotation","motivation":"painting","target":"c","body":{"id":"i","type":"Image","format":"image/jpeg","service":[{{{service}}}]}}]}]}]}
                     """;

        var written = JObject.Parse(IiifSerializer.Serialize(IiifSerializer.DeserializeManifest(json)));

        JToken.DeepEquals(written["service"]![0], JObject.Parse(service)).Should().BeTrue(Compact(written["service"]));
        JToken.DeepEquals(written.SelectToken("items[0].items[0].items[0].body.service[0]"), JObject.Parse(service)).Should().BeTrue();
    }

    [Theory]
    [InlineData("""{"@id":"https://example.org/i","profile":"level2"}""", "ImageService3")]
    [InlineData("""{"@context":"http://iiif.io/api/image/2/context.json","@id":"https://example.org/i"}""", "ImageService2")]
    [InlineData("""{"@context":"http://library.stanford.edu/iiif/image-api/1.1/context.json","@id":"https://example.org/i"}""", "ImageService1")]
    [InlineData("""{"@id":"https://example.org/i","protocol":"http://iiif.io/api/image"}""", "ImageService3")]
    public void Deserialize_Should_StillRecognizeAShortImageService(string service, string type)
    {
        var json = $$$"""{"@context":"http://iiif.io/api/presentation/2/context.json","@id":"m","@type":"sc:Manifest","label":"Test","service":{{{service}}}}""";

        var read = IiifSerializer.DeserializeManifest(json).Service.Single().Should().BeOfType<Properties.Services.Service>().Subject;

        (read.Protocol, read.Type).Should().Be(("http://iiif.io/api/image", type));
    }
}
