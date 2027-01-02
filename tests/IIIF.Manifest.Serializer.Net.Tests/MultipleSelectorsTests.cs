using System.Linq;
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Shared.Content.Resources;
using IIIF.Manifests.Serializer.Shared.Selectors;
using IIIF.Manifests.Serializer.Viewer;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

/// <summary>
///     A <c>selector</c> that is an array: several descriptions of the same part, e.g. a rectangle and an exact outline.
/// </summary>
public class MultipleSelectorsTests
{
    private const string Rectangle = """{"type":"FragmentSelector","conformsTo":"http://www.w3.org/TR/media-frags/","value":"xywh=10,20,30,40"}""";
    private const string Outline = """{"type":"SvgSelector","value":"<svg><path d='M10,20 L40,20 L40,60 z'/></svg>"}""";
    private const string TextBody = """{"type":"TextualBody","value":"A ship"}""";

    [Theory]
    [InlineData($"[{Rectangle},{Outline}]", $"[{Rectangle},{Outline}]", 2)]
    [InlineData($"[{Outline}]", Outline, 1)]
    [InlineData(Rectangle, Rectangle, 1)]
    public void Selector_OfTarget_RoundTrips(string selector, string expected, int count)
    {
        var manifest = IiifSerializer.DeserializeManifest(ManifestJson(TextBody, Target(selector)));

        var target = GetAnnotation(manifest).Target;
        target.Selectors.Should().HaveCount(count);
        target.Selector.Should().BeSameAs(target.Selectors.First());
        manifest.HasChanges.Should().BeFalse();
        ShouldBeJson(WrittenAnnotation(manifest)["target"]!["selector"]!, expected);
    }

    [Theory]
    [InlineData($"[{Rectangle},{Outline}]", 2)]
    [InlineData(Outline, 1)]
    public void Selector_OfBody_RoundTrips(string selector, int count)
    {
        var body = $$"""{"type":"SpecificResource","source":{"id":"https://example.org/i.jpg","type":"Image","format":"image/jpeg"},"selector":{{selector}}}""";

        var manifest = IiifSerializer.DeserializeManifest(ManifestJson(body, "\"https://example.org/c\""));

        GetAnnotation(manifest).Body.Should().BeOfType<SpecificResource>().Which.Selectors.Should().HaveCount(count);
        ShouldBeJson(WrittenAnnotation(manifest)["body"]!["selector"]!, selector);
    }

    [Fact]
    public void Selector_EmptyArray_IsNoSelector()
    {
        var manifest = IiifSerializer.DeserializeManifest(ManifestJson(TextBody, Target("[]")));

        GetAnnotation(manifest).Target.Selector.Should().BeNull();
        GetAnnotation(manifest).Target.Selectors.Should().BeEmpty();
    }

    [Fact]
    public void SpecificResource_PlainJsonConvert_RoundTrips()
    {
        var resource = new SpecificResource(new BaseResource("https://example.org/text", "Text"));
        JObject.Parse(JsonConvert.SerializeObject(resource)).ContainsKey("selector").Should().BeFalse();
        resource.SetSelector(FragmentSelector.ForRegion(1, 2, 3, 4)).AddSelector(new SvgSelector("<svg/>"));

        var read = JsonConvert.DeserializeObject<SpecificResource>(JsonConvert.SerializeObject(resource));

        read!.Selectors.Select(x => x.GetType()).Should().Equal(typeof(FragmentSelector), typeof(SvgSelector));
    }

    [Fact]
    public void SetSelector_AfterAddSelector_ReplacesAll()
    {
        var target = new AnnotationTarget("https://example.org/c").AddSelector(FragmentSelector.ForRegion(1, 2, 3, 4)).AddSelector(new SvgSelector("<svg/>"));
        var point = PointSelector.ForSpatialPoint(1, 2);

        target.SetSelector(point);

        target.Selectors.Should().Equal(point);
    }

    [Theory]
    [InlineData($"[{Rectangle},{Outline}]")]
    [InlineData($"[{Outline},{Rectangle}]")]
    public void ViewerAndEditor_Should_UseTheRectangleWhateverTheOrder(string selector)
    {
        var painted = GetCanvas(IiifSerializer.DeserializeManifest(ManifestJson(
            """{"id":"https://example.org/i.jpg","type":"Image","format":"image/jpeg","height":10,"width":10}""", Target(selector), "painting")));
        painted.GetPaintedImages().Single().Bounds.Should().Be(new ContentRegion(10, 20, 30, 40));

        var commented = IiifSerializer.DeserializeManifest(ManifestJson(TextBody, Target(selector)));
        var view = new CanvasNavigator(commented).CurrentView!;
        view.HitTest(new ContentPoint(15, 25)).First().Region.Should().Be(new ContentRegion(10, 20, 30, 40));
    }

    private static void ShouldBeJson(JToken actual, string expected)
    {
        JToken.DeepEquals(actual, JToken.Parse(expected)).Should().BeTrue(actual.ToString());
    }

    private static string Target(string selector)
    {
        return $$"""{"type":"SpecificResource","source":"https://example.org/c","selector":{{selector}}}""";
    }

    private static Canvas GetCanvas(Manifest manifest)
    {
        return manifest.Items.OfType<Canvas>().Single();
    }

    private static Annotation GetAnnotation(Manifest manifest)
    {
        return GetCanvas(manifest).Items.OfType<AnnotationPage>().Single().Items.OfType<Annotation>().Single();
    }

    private static JToken WrittenAnnotation(Manifest manifest)
    {
        return JObject.Parse(IiifSerializer.Serialize(manifest))["items"]![0]!["items"]![0]!["items"]![0]!;
    }

    private static string ManifestJson(string body, string target, string motivation = "commenting")
    {
        return $$"""
            {"@context":"http://iiif.io/api/presentation/3/context.json","id":"https://example.org/m","type":"Manifest","label":{"en":["Test"]},
             "items":[{"id":"https://example.org/c","type":"Canvas","height":100,"width":100,
              "items":[{"id":"https://example.org/p","type":"AnnotationPage","items":[
               {"id":"https://example.org/a","type":"Annotation","motivation":"{{motivation}}","body":{{body}},"target":{{target}}} ]}]}]}
            """;
    }
}
