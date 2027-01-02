using System.Linq;
using IIIF.Manifests.Serializer.Nodes;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

/// <summary>Reads 2.x documents in the shapes that the specification allows, and expects nothing to be lost.</summary>
public class KeepEverythingV2Tests
{
    private static readonly IiifSerializerOptions V2 = new(IiifPresentationVersion.V2_1);

    private static string Document(string properties, string type = "sc:Manifest")
    {
        return $$"""{"@context":"http://iiif.io/api/presentation/2/context.json","@id":"m","@type":"{{type}}","label":"L",{{properties}}}""";
    }

    private static string Canvas(string resource, string more = "")
    {
        return Document($$"""
                          "sequences":[{"@id":"s","@type":"sc:Sequence","label":"Normal","canvases":[{"@id":"c","@type":"sc:Canvas","label":"c","height":10,"width":10,
                            "images":[{"@id":"a","@type":"oa:Annotation","motivation":"sc:painting","resource":{{resource}},"on":"c"}]{{more}}}]}]
                          """);
    }

    private static Manifest Read(string json)
    {
        var manifest = IiifSerializer.DeserializeManifest(json);
        manifest.HasChanges.Should().BeFalse();
        return manifest;
    }

    private static JObject V3(Manifest manifest)
    {
        return JObject.Parse(IiifSerializer.Serialize(manifest));
    }

    private static JObject BackToV2(Manifest manifest)
    {
        return JObject.Parse(IiifSerializer.Serialize(manifest, V2));
    }

    private static string?[] Texts(JToken token, string path)
    {
        return token.SelectTokens(path).Select(x => (string?)x).ToArray();
    }

    [Theory]
    [InlineData("seeAlso", "seeAlso")]
    [InlineData("rendering", "rendering")]
    [InlineData("within", "partOf")]
    [InlineData("thumbnail", "thumbnail")]
    [InlineData("related", "homepage")]
    public void Link_AsOneAddress_IsRead(string name, string v3Name)
    {
        var manifest = Read(Document($"\"{name}\":\"http://e/x\""));

        Texts(V3(manifest), $"{v3Name}[*].id").Should().Equal("http://e/x");
        BackToV2(manifest).ToString().Should().Contain("http://e/x");
    }

    [Theory]
    [InlineData("seeAlso", "seeAlso")]
    [InlineData("within", "partOf")]
    [InlineData("thumbnail", "thumbnail")]
    [InlineData("related", "homepage")]
    public void Link_AsAList_IsReadCompletely(string name, string v3Name)
    {
        Texts(V3(Read(Document($$"""
                                 "{{name}}":["http://e/x",{"@id":"http://e/y"}]
                                 """))), $"{v3Name}[*].id").Should().Equal("http://e/x", "http://e/y");
    }

    [Fact]
    public void Logo_AsAList_IsKept()
    {
        var manifest = Read(Document("""
                                     "logo":["http://e/x",{"@id":"http://e/y"}]
                                     """));

        manifest.Logos.Select(x => x.Id).Should().Equal("http://e/x", "http://e/y");
        Texts(BackToV2(manifest), "logo[*].@id").Should().Equal("http://e/x", "http://e/y");
    }

    [Fact]
    public void LicenseAndViewingHint_AsLists_AreKept()
    {
        var written = BackToV2(Read(Document("""
                                             "license":["http://e/x","http://e/y"],"viewingHint":["paged","x"]
                                             """)));

        Texts(written, "license[*]").Should().Equal("http://e/x", "http://e/y");
        Texts(written, "viewingHint[*]").Should().Equal("paged", "x");
    }

    [Fact]
    public void Rights_SetAfterReading_ReplaceEveryLicense()
    {
        var manifest = Read(Document("""
                                     "license":["http://e/x","http://e/y"]
                                     """));

        manifest.SetRights(new Rights("http://e/new"));

        ((string?)BackToV2(manifest)["license"]).Should().Be("http://e/new");
    }

    [Fact]
    public void Within_WithALabel_KeepsItAndItsType()
    {
        var partOf = V3(Read(Document("""
                                      "within":{"@id":"http://e/x","@type":"sc:Collection","label":"Top"}
                                      """)))["partOf"]![0]!;

        ((string?)partOf["type"]).Should().Be("Collection");
        partOf["label"]!.ToString().Should().Contain("Top");
    }

    [Fact]
    public void Text_ThatLooksLikeADate_IsNotReformatted()
    {
        var written = IiifSerializer.Serialize(Read(Document("""
                                                             "metadata":[{"label":"d","value":"2019-10-02T00:00:00Z"}],"foo":"2019-10-03T00:00:00Z"
                                                             """)), V2);

        written.Should().Contain("\"2019-10-02T00:00:00Z\"").And.Contain("\"2019-10-03T00:00:00Z\"");
    }

    [Fact]
    public void Service_AsAnAddress_IsRead()
    {
        Texts(BackToV2(Read(Document("\"service\":\"http://e/x\""))), "$..service.@id").Should().Equal("http://e/x");
    }

    [Fact]
    public void Sequence_WithDescriptiveProperties_KeepsThem()
    {
        var sequence = BackToV2(Read(Document("""
                                              "sequences":[{"@id":"s","@type":"sc:Sequence","label":"Normal","metadata":[{"label":"a","value":"b"}],"rendering":{"@id":"http://e/pdf","label":"pdf"},
                                                "canvases":[{"@id":"c","@type":"sc:Canvas","label":"c","height":1,"width":1,"images":[]}]}]
                                              """)))["sequences"]![0]!;

        sequence["label"]!.ToString().Should().Contain("Normal");
        sequence["metadata"]!.ToString().Should().Contain("b");
        sequence["rendering"]!.ToString().Should().Contain("http://e/pdf");
    }

    [Fact]
    public void Collection_WithMembers_ReadsThemWithTheirLabels()
    {
        var collection = IiifSerializer.DeserializeCollection(Document("""
                                                                       "members":[{"@id":"m1","@type":"sc:Manifest","label":"M1","thumbnail":{"@id":"http://e/x"}},{"@id":"c1","@type":"sc:Collection","label":"C1"}]
                                                                       """, "sc:Collection"));

        collection.HasChanges.Should().BeFalse();
        var written = JObject.Parse(IiifSerializer.Serialize(collection));
        Texts(written, "items[*].id").Should().Equal("m1", "c1");
        Texts(written, "items[*].type").Should().Equal("Manifest", "Collection");
        written["items"]![0]!["label"]!.ToString().Should().Contain("M1");
        Texts(written, "items[0].thumbnail[*].id").Should().Equal("http://e/x");
    }

    [Fact]
    public void Collection_WithManifestObjects_ReadsTheirLabels()
    {
        var collection = IiifSerializer.DeserializeCollection(Document("""
                                                                       "manifests":[{"@id":"m1","@type":"sc:Manifest","label":"M1"}]
                                                                       """, "sc:Collection"));

        JObject.Parse(IiifSerializer.Serialize(collection))["items"]![0]!["label"]!.ToString().Should().Contain("M1");
        JObject.Parse(IiifSerializer.Serialize(collection, V2)).SelectToken("manifests[0].label")!.ToString().Should().Contain("M1");
    }

    [Fact]
    public void Collection_BuiltInCode_WritesItsManifestsWithIdTypeAndLabel()
    {
        var manifest = new Manifest("m1", new Label("M1")).AddItem(new Canvas("c", new Label("c"), 1, 1));
        var collection = new Collection("top", new Label("T")).AddItem(manifest);

        var written = (JObject)JObject.Parse(IiifSerializer.Serialize(collection, V2)).SelectToken("manifests[0]")!;

        ((string?)written["@id"]).Should().Be("m1");
        ((string?)written["@type"]).Should().Be("sc:Manifest");
        written["label"]!.ToString().Should().Contain("M1");
        written.ContainsKey("sequences").Should().BeFalse();
    }

    [Fact]
    public void RangeMembers_KeepTheirLabels()
    {
        var written = BackToV2(Read(Document("""
                                             "structures":[{"@id":"r","@type":"sc:Range","label":"r","members":[{"@id":"c","@type":"sc:Canvas","label":"cl"},{"@id":"r2","@type":"sc:Range","label":"rl"}]}]
                                             """)));

        var members = written["structures"]![0]!["members"]!;
        members[0]!["label"]!.ToString().Should().Contain("cl");
        members[1]!["label"]!.ToString().Should().Contain("rl");
    }

    [Fact]
    public void OtherContent_KeepsItsProperties()
    {
        const string image = """{"@id":"i","@type":"dctypes:Image"}""";

        Texts(V3(Read(Canvas(image, ""","otherContent":["http://e/l"]"""))), "items[0].annotations[*].id").Should().Equal("http://e/l");
        BackToV2(Read(Canvas(image, ""","otherContent":[{"@id":"l","@type":"sc:AnnotationList","label":"List"}]"""))).SelectToken("sequences[0].canvases[0].otherContent[0].label")!.ToString().Should().Contain("List");
    }

    [Fact]
    public void ImageChoice_BecomesAChoiceInV3()
    {
        var manifest = Read(Canvas("""{"@type":"oa:Choice","default":{"@id":"1","@type":"dctypes:Image","label":"Color"},"item":[{"@id":"2","@type":"dctypes:Image","label":"X"}]}"""));

        var body = V3(manifest).SelectToken("items[0].items[0].items[0].body")!;
        ((string?)body["type"]).Should().Be("Choice");
        Texts(body, "items[*].id").Should().Equal("1", "2");
        Texts(body, "items[*].type").Should().Equal("Image", "Image");
        Texts(BackToV2(manifest), "$..resource.default.@id").Should().Equal("1");
    }

    [Fact]
    public void PartOfAnImage_BecomesASpecificResourceInV3()
    {
        var body = V3(Read(Canvas("""
                                  {"@id":"http://e/i/50,50,10,10/full/0/default.jpg","@type":"oa:SpecificResource","full":{"@id":"http://e/i.jpg","@type":"dctypes:Image"},
                                   "selector":{"@context":"http://iiif.io/api/annex/openannotation/context.json","@type":"iiif:ImageApiSelector","region":"50,50,10,10"}}
                                  """))).SelectToken("items[0].items[0].items[0].body")!;

        ((string?)body["type"]).Should().Be("SpecificResource");
        ((string?)body.SelectToken("source.id")).Should().Be("http://e/i.jpg");
        JToken.DeepEquals(body["selector"], JObject.Parse("""{"type":"ImageApiSelector","region":"50,50,10,10"}""")).Should().BeTrue();
    }

    [Theory]
    [InlineData("http://iiif.io/api/image/2/context.json", "ImageService2")]
    [InlineData("http://library.stanford.edu/iiif/image-api/1.1/context.json", "ImageService1")]
    public void ImageService_WithoutAType_GetsTheVersionOfItsContext(string context, string type)
    {
        var manifest = Read(Canvas($$"""{"@id":"i","@type":"dctypes:Image","service":{"@context":"{{context}}","@id":"http://e/i"} }"""));

        V3(manifest).SelectToken("items[0].items[0].items[0].body.service[0]")!.ToString().Should().Contain(type);
    }
}
