using System.Linq;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

public class SeveralAnnotationPagesTests
{
    private const string Json = """
                                {"@context":"http://iiif.io/api/presentation/3/context.json","id":"m","type":"Manifest","label":{"en":["Test"]},
                                 "items":[{"id":"c","type":"Canvas","height":1,"width":1,"items":[
                                   {"id":"p1","type":"AnnotationPage","items":[{"id":"a1","type":"Annotation","motivation":"painting","target":"c","body":{"id":"i1","type":"Image","format":"image/jpeg"}}]},
                                   {"id":"p2","type":"AnnotationPage","items":[{"id":"a2","type":"Annotation","motivation":"painting","target":"c","body":{"id":"i2","type":"Image","format":"image/jpeg"}}]},
                                   {"id":"p3","type":"AnnotationPage","items":[]}]}]}
                                """;

    private static Annotation Image(string id, string imageId)
    {
        return new Annotation(id, new ImageResource(imageId, "image/jpeg"), "c");
    }

    private static string[] Pages(Canvas canvas)
    {
        return canvas.Items.Cast<AnnotationPage>()
            .Select(page => $"{page.Id}: {string.Join(", ", page.Items.Cast<Annotation>().Select(x => $"{x.Id}={((ImageResource)x.Body).Id}"))}").ToArray();
    }

    private static Canvas Read()
    {
        return (Canvas)IiifSerializer.DeserializeManifest(Json).Items.Single();
    }

    [Fact]
    public void RoundTrip_Should_KeepThePagesAndTheirIds()
    {
        var written = JObject.Parse(IiifSerializer.Serialize(IiifSerializer.DeserializeManifest(Json)));

        written.SelectTokens("items[0].items[*].id").Select(x => (string?)x).Should().Equal("p1", "p2", "p3");
        written.SelectTokens("items[0].items[*].items[*].id").Select(x => (string?)x).Should().Equal("a1", "a2");
    }

    [Fact]
    public void Deserialize_Should_NameAPageWithoutAnId()
    {
        var canvas = (Canvas)IiifSerializer.DeserializeManifest(Json.Replace("\"id\":\"p1\",", "").Replace("\"id\":\"p2\",", "")).Items.Single();

        canvas.Items.Select(x => x.Id).Should().Equal("c/page", "c/page/2", "p3");
    }

    [Fact]
    public void V2_Should_HaveTheImagesOfAllPages()
    {
        var written = JObject.Parse(IiifSerializer.Serialize(IiifSerializer.DeserializeManifest(Json), new IiifSerializerOptions(IiifPresentationVersion.V2_1)));

        written.SelectTokens("sequences[0].canvases[0].images[*].resource.@id").Select(x => (string?)x).Should().Equal("i1", "i2");
    }

    [Fact]
    public void AddAnnotation_Should_ReplaceAnAnnotationOnItsOwnPage()
    {
        var canvas = Read();

        canvas.AddAnnotation(Image("a2", "new")).AddAnnotation(Image("a3", "i3"));

        Pages(canvas).Should().Equal("p1: a1=i1, a3=i3", "p2: a2=new", "p3: ");
    }

    [Fact]
    public void AddAnnotation_Should_LeaveOnlyOneAnnotationWithItsId()
    {
        var canvas = Read();
        var secondPage = (AnnotationPage)canvas.Items.ElementAt(1);
        secondPage.AddItem(Image("a1", "duplicate"));

        canvas.AddAnnotation(Image("a1", "new"));

        Pages(canvas).Should().Equal("p1: a1=new", "p2: a2=i2", "p3: ");
    }

    [Fact]
    public void AddAnnotation_Should_RemoveAPageThatBecomesEmpty()
    {
        var canvas = Read();
        canvas.InsertItem(0, new AnnotationPage("p0").AddItem(Image("a2", "duplicate")));

        canvas.AddAnnotation(Image("a2", "new"));

        Pages(canvas).Should().Equal("p0: a2=new", "p1: a1=i1", "p3: ");
    }
}
