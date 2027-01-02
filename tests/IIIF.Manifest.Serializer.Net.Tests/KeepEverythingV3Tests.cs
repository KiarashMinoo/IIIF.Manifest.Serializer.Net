using System.Linq;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Shared.Selectors;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

/// <summary>Reads 3.0 documents and expects the same JSON when they are saved unchanged.</summary>
public class KeepEverythingV3Tests
{
    private const string Context = "\"@context\":\"http://iiif.io/api/presentation/3/context.json\"";

    private const string PaintedCanvas = """
                                         {"id":"c","type":"Canvas","height":10,"width":10,"items":[{"id":"p","type":"AnnotationPage","items":[
                                           {"id":"a","type":"Annotation","motivation":"painting","body":{"id":"i","type":"Image","format":"image/jpeg"},"target":"c"}]}]}
                                         """;

    // Every descriptive property with more than the library has typed properties for.
    private const string Descriptive = """
                                       "metadata":[{"label":{"en":["a"]},"value":{"en":["b"]}}],"summary":{"en":["s"]},
                                       "thumbnail":[{"id":"t1","type":"Image","foo":1},{"id":"t2","type":"Image"}],
                                       "homepage":[{"id":"h","type":"Text","label":{"en":["t"]},"format":"text/html","language":["en"]}],
                                       "seeAlso":[{"id":"s","type":"Dataset","profile":"p"}],
                                       "rendering":[{"id":"r","type":"Image","label":{"en":["t"]},"format":"text/html"}],
                                       "rights":"http://creativecommons.org/licenses/by/4.0/",
                                       "requiredStatement":{"label":{"en":["A"]},"value":{"en":["V"]}},
                                       "partOf":[{"id":"o","type":"Collection","label":{"en":["P"]}}],
                                       "behavior":["paged"],"navDate":"2020-01-01T00:00:00Z",
                                       "service":[{"id":"x","type":"Foo","profile":"x"}],"foo":{"a":1}
                                       """;

    private const string Provider = """
                                    "provider":[{"id":"ag","type":"Agent","label":{"en":["P"]},"homepage":[{"id":"h","type":"Text","label":{"en":["t"]},"format":"text/html"}],
                                      "logo":[{"id":"l","type":"Image"}],"foo":1}]
                                    """;

    private static void ShouldBe(string written, string expected)
    {
        JToken.DeepEquals(JObject.Parse(written), JObject.Parse(expected)).Should().BeTrue("it should be\n{0}\nand not\n{1}", expected, written);
    }

    private static void ShouldKeepManifest(string json)
    {
        var manifest = IiifSerializer.DeserializeManifest(json);

        manifest.HasChanges.Should().BeFalse();
        ShouldBe(IiifSerializer.Serialize(manifest), json);
    }

    private static string WithAnnotation(string annotation)
    {
        return $$"""{{{Context}},"id":"m","type":"Manifest","label":{"en":["L"]},"items":[{"id":"c","type":"Canvas","height":10,"width":10,"items":[{"id":"p","type":"AnnotationPage","items":[]}],"annotations":[{"id":"n","type":"AnnotationPage","items":[{{annotation}}]}]}]}""";
    }

    [Fact]
    public void Manifest_WithEveryProperty_IsKept()
    {
        ShouldKeepManifest($$"""{{{Context}},"id":"m","type":"Manifest","label":{"en":["L"]},{{Descriptive}},{{Provider}},"placeholderCanvas":{{PaintedCanvas}},"accompanyingCanvas":{{PaintedCanvas}},"items":[{{PaintedCanvas}}]}""");
    }

    [Fact]
    public void Canvas_WithEveryProperty_IsKept()
    {
        var canvas = PaintedCanvas.TrimEnd('}');
        ShouldKeepManifest($$"""{{{Context}},"id":"m","type":"Manifest","label":{"en":["L"]},"items":[{{canvas}},{{Descriptive}},"duration":1.5}]}""");
    }

    [Fact]
    public void Collection_WithEveryProperty_IsKept()
    {
        var json = $$"""
                     {{{Context}},"id":"top","type":"Collection","label":{"en":["T"]},{{Descriptive}},{{Provider}},"items":[
                       {"id":"m","type":"Manifest","label":{"en":["x"]},"thumbnail":[{"id":"t","type":"Image"}],"summary":{"en":["s"]},"navDate":"2020-01-01T00:00:00Z",
                        "navPlace":{"id":"np","type":"FeatureCollection","features":[]} },
                       {"id":"c2","type":"Collection","label":{"en":["y"]},"items":[{"id":"m2","type":"Manifest","label":{"en":["z"]} }]}]}
                     """;
        var collection = IiifSerializer.DeserializeCollection(json);

        collection.HasChanges.Should().BeFalse();
        ShouldBe(IiifSerializer.Serialize(collection), json);
    }

    [Fact]
    public void CollectionItem_BuiltInCode_IsStillWrittenAsAReference()
    {
        var collection = new Collection("top", new Label("T")).AddItem(new Manifest("m", new Label("M")).AddItem(new Canvas("c", new Label("c"), 1, 1)));

        var item = (JObject)JObject.Parse(IiifSerializer.Serialize(collection))["items"]![0]!;

        item.ContainsKey("items").Should().BeFalse();
    }

    [Theory]
    [InlineData("""{"id":"q","type":"Annotation","motivation":"commenting","target":"c"}""")]
    [InlineData("""{"id":"q","type":"Annotation","motivation":"tagging","body":"http://e/tag","target":"c"}""")]
    [InlineData("""{"id":"q","type":"Annotation","motivation":"commenting","body":{"type":"SpecificResource","source":"http://e/w"},"target":"c"}""")]
    [InlineData("""{"id":"q","type":"Annotation","motivation":"commenting","body":{"id":"ch","type":"Choice","items":[{"type":"TextualBody","value":"a"}]},"target":"c"}""")]
    [InlineData("""{"id":"q","type":"Annotation","motivation":"commenting","body":{"id":"t","type":"TextualBody","value":"v","label":{"en":["x"]}},"target":"c"}""")]
    [InlineData("""{"id":"q","type":"Annotation","motivation":"commenting","body":{"id":"i","type":"Image"},"target":"c"}""")]
    [InlineData("""{"id":"q","type":"Annotation","motivation":"commenting","body":{"id":"i","type":"Image","height":5,"width":6,"foo":1,"thumbnail":[{"id":"x","type":"Image"}]},"target":"c"}""")]
    [InlineData("""{"id":"q","type":"Annotation","motivation":"commenting","body":{"id":"v","type":"Video","format":"video/mp4","duration":3.0,"height":1,"width":1,"language":"en"},"target":"c"}""")]
    [InlineData("""{"id":"q","type":"Annotation","motivation":"commenting","body":{"id":"d","type":"Dataset","format":"a/b","label":{"en":["x"]},"language":"en","service":[{"id":"x","type":"Foo"}]},"target":"c"}""")]
    [InlineData("""{"id":"q","type":"Annotation","motivation":"commenting","body":{"type":"TextualBody","value":"v"},"target":"c","label":{"en":["x"]},"metadata":[{"label":{"en":["a"]},"value":{"en":["b"]}}],"seeAlso":[{"id":"x","type":"Dataset"}]}""")]
    [InlineData("""{"id":"q","type":"Annotation","motivation":"commenting","body":{"type":"TextualBody","value":"v"},"target":"c","stylesheet":{"type":"CssStylesheet","value":".a{}"}}""")]
    [InlineData("""{"id":"q","type":"Annotation","motivation":"commenting","body":{"type":"TextualBody","value":"v"},"target":{"type":"SpecificResource","source":"c","selector":{"type":"TextQuoteSelector","exact":"a"}}}""")]
    [InlineData("""{"id":"q","type":"Annotation","motivation":"commenting","body":{"type":"TextualBody","value":"v"},"target":{"id":"c","type":"Canvas","partOf":[{"id":"o","type":"Manifest","label":{"en":["x"]}}],"label":{"en":["x"]}}}""")]
    public void Annotation_IsKept(string annotation)
    {
        ShouldKeepManifest(WithAnnotation(annotation));
    }

    [Fact]
    public void AnnotationPage_WithDescriptiveProperties_IsKept()
    {
        ShouldKeepManifest($$"""{{{Context}},"id":"m","type":"Manifest","label":{"en":["L"]},"items":[{"id":"c","type":"Canvas","height":1,"width":1,"items":[{"id":"p","type":"AnnotationPage","items":[]}],"annotations":[{"id":"n","type":"AnnotationPage","label":{"en":["Notes"]},"metadata":[{"label":{"en":["a"]},"value":{"en":["b"]} }],"partOf":[{"id":"l","type":"AnnotationCollection","label":{"en":["Layer"]} }],"next":"n2"}]}]}""");
    }

    [Fact]
    public void Ranges_WithSelectorsAndVendorProperties_AreKept()
    {
        ShouldKeepManifest($$"""
                             {{{Context}},"id":"m","type":"Manifest","label":{"en":["L"]},"start":{"id":"st","type":"SpecificResource","source":"c","selector":{"type":"PointSelector","t":3.5} },
                              "items":[{{PaintedCanvas}}],"structures":[{"id":"r","type":"Range","label":{"en":["R"]},"foo":1,"items":[
                                {"id":"c","type":"Canvas"},{"type":"SpecificResource","source":"c","selector":{"type":"FragmentSelector","value":"xywh=0,0,1,1"} }]}]}
                             """);
    }

    [Fact]
    public void AnnotationCollection_WithDescriptiveProperties_IsKept()
    {
        var json = $$"""{{{Context}},"id":"ac","type":"AnnotationCollection","label":{"en":["T"]},"total":2,"first":{"id":"p1","type":"AnnotationPage"},"last":"p2","summary":{"en":["s"]},"rights":"http://creativecommons.org/licenses/by/4.0/","partOf":[{"id":"m","type":"Manifest"}]}""";

        ShouldBe(IiifSerializer.Serialize(IiifSerializer.DeserializeAnnotationCollection(json)), json);
    }

    [Fact]
    public void Context_WithAnExtension_IsKept()
    {
        ShouldKeepManifest($$"""{"@context":["http://example.org/ext.json","http://iiif.io/api/presentation/3/context.json"],"id":"m","type":"Manifest","label":{"en":["L"]},"items":[{{PaintedCanvas}}]}""");
    }

    [Fact]
    public void ImageSize_MissingInTheDocument_IsNotInvented()
    {
        var manifest = IiifSerializer.DeserializeManifest($$"""{{{Context}},"id":"m","type":"Manifest","label":{"en":["L"]},"items":[{{PaintedCanvas}}]}""");

        var image = (ImageResource)((Annotation)((AnnotationPage)((Canvas)manifest.Items.Single()).Items.Single()).Items.Single()).Body;

        image.Height.Should().BeNull();
        image.Width.Should().BeNull();
    }

    [Fact]
    public void UnknownSelector_GivesItsTypeAndJson()
    {
        var manifest = IiifSerializer.DeserializeManifest(WithAnnotation("""{"id":"q","type":"Annotation","motivation":"commenting","target":{"type":"SpecificResource","source":"c","selector":{"type":"TextQuoteSelector","exact":"a"}}}"""));
        var annotation = (Annotation)((Canvas)manifest.Items.Single()).Annotations.Single().Items.Single();

        annotation.Bodies.Should().BeEmpty();
        annotation.Target.Selector.Should().BeOfType<UnknownSelector>().Which.Type.Should().Be("TextQuoteSelector");
    }

    [Fact]
    public void Thumbnails_ChangedAfterReading_ReplaceTheOnesThatWereRead()
    {
        var manifest = IiifSerializer.DeserializeManifest($$"""{{{Context}},"id":"m","type":"Manifest","label":{"en":["L"]},{{Descriptive}},"items":[{{PaintedCanvas}}]}""");
        manifest.Thumbnails.Select(x => x.Id).Should().Equal("t1", "t2");

        manifest.AddThumbnail(new Thumbnail("t3"));
        manifest.Thumbnails.Select(x => x.Id).Should().Equal("t1", "t2", "t3");
        manifest.HasChanges.Should().BeTrue();

        manifest.SetThumbnail(new Thumbnail("new"));
        JObject.Parse(IiifSerializer.Serialize(manifest)).SelectTokens("thumbnail[*].id").Select(x => (string?)x).Should().Equal("new");
    }

    [Fact]
    public void V2Output_OfAV3Document_HasNoV3OnlyProperties()
    {
        var manifest = IiifSerializer.DeserializeManifest($$"""{{{Context}},"id":"m","type":"Manifest","label":{"en":["L"]},{{Descriptive}},{{Provider}},"items":[{{PaintedCanvas}}]}""");

        var json = IiifSerializer.Serialize(manifest, new IiifSerializerOptions(IiifPresentationVersion.V2_1));
        var written = JObject.Parse(json);

        written.Properties().Select(x => x.Name).Should().NotContain(x => x.StartsWith("3.0:") || x == "partOf" || x == "requiredStatement" || x == "summary");
        ((JObject)written["foo"]!)["a"]!.Value<int>().Should().Be(1);
        IiifSerializer.DeserializeManifest(json).Thumbnails.Select(x => x.Id).Should().Equal("t1", "t2");
    }
}
