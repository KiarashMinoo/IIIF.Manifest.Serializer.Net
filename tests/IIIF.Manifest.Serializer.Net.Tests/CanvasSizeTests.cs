using System.Linq;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Validation;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

public class CanvasSizeTests
{
    private static readonly IiifSerializerOptions V2 = new(IiifPresentationVersion.V2_1);

    private static string V3(string canvasProperties)
    {
        return $$$"""{"@context":"http://iiif.io/api/presentation/3/context.json","id":"m","type":"Manifest","label":{"en":["Test"]},"items":[{"id":"c","type":"Canvas"{{{canvasProperties}}}}]}""";
    }

    [Fact]
    public void V3_CanvasWithOnlyADuration_Should_GetNoSize()
    {
        var manifest = IiifSerializer.DeserializeManifest(V3(""","duration":12.5"""));

        var canvas = (Canvas)manifest.Items.Single();
        (canvas.Height, canvas.Width, canvas.Duration).Should().Be((null, null, 12.5));
        foreach (var written in new[] { JObject.Parse(IiifSerializer.Serialize(manifest))["items"]![0]!, JObject.Parse(IiifSerializer.Serialize(manifest, V2)).SelectToken("sequences..canvases")!.First! })
        {
            var names = ((JObject)written).Properties().Select(x => x.Name);
            names.Should().Contain("duration").And.NotContain("height").And.NotContain("width");
        }

        IiifValidator.ValidateManifest(manifest).Errors.Should().NotContain(x => x.RuleId == "canvas-dimensions-required");
    }

    [Fact]
    public void V3_CanvasWithoutSizeAndDuration_Should_BeReported()
    {
        var manifest = IiifSerializer.DeserializeManifest(V3(""));

        IiifValidator.ValidateManifest(manifest).Errors.Should().Contain(x => x.RuleId == "canvas-dimensions-required");
    }

    [Fact]
    public void V2_CanvasWithoutSize_Should_GetNone()
    {
        const string json = """
                            {"@context":"http://iiif.io/api/presentation/2/context.json","@id":"m","@type":"sc:Manifest","label":"Test",
                             "sequences":[{"@type":"sc:Sequence","canvases":[{"@id":"c","@type":"sc:Canvas","label":"1"}]}]}
                            """;

        var canvas = (Canvas)IiifSerializer.DeserializeManifest(json).Items.Single();

        (canvas.Height, canvas.Width).Should().Be((null, null));
    }
}
