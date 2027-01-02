using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.ContentState;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Tests.Viewer;

public class ContentLinkTests
{
    private const string ManifestId = "https://example.org/manifest";
    private const string CanvasId = "https://example.org/canvas";

    private static readonly CanvasTarget Part = new(CanvasId, new ContentRegion(100, 200, 300, 400));

    public static TheoryData<string> Forms =>
    [
        $"https://viewer.example.org/?iiif-content={Encoded()}",
        $"https://viewer.example.org/?a=b&iiif-content={Encoded()}&c=d#page",
        Encoded(),
        $"  {Encoded()}\n",
        ContentStateCodec.Encode(new ContentState(Target(), new ContentStateTarget("https://example.org/other"))),
        new ContentState(Target()).Serialize(),
        $$"""{"id":"{{CanvasId}}#xywh=100,200,300,400","type":"Canvas","partOf":[{"id":"{{ManifestId}}","type":"Manifest"}]}""",
        $$"""{"id":"{{CanvasId}}#xywh=pixel:100,200,300,400","type":"Canvas","partOf":"{{ManifestId}}"}""",
        $$"""{"id":"{{CanvasId}}#xywh=percent:10,10,30,20","type":"Canvas","partOf":[{"id":"{{ManifestId}}","type":"Manifest"}]}"""
    ];

    [Theory]
    [MemberData(nameof(Forms))]
    public void TryParse_EveryForm_LeadsToThePart(string text)
    {
        ContentLink.TryParse(text, out var link).Should().BeTrue();

        link!.ManifestId.Should().Be(ManifestId);
        link.FindTarget(CreateManifest()).Should().Be(Part);
    }

    [Theory]
    [InlineData(ManifestId)]
    [InlineData("https://viewer.example.org/?iiif-content=" + ManifestId)]
    [InlineData("https://viewer.example.org/?iiif-content=https%3A%2F%2Fexample.org%2Fmanifest")]
    [InlineData("""{"id":"https://example.org/manifest","type":"Manifest","partOf":[{"id":"https://example.org/all","type":"Collection"}]}""")]
    public void TryParse_Manifest_LeadsToNoCanvas(string text)
    {
        ContentLink.TryParse(text, out var link).Should().BeTrue();

        link!.ManifestId.Should().Be(ManifestId);
        link.FindTarget(CreateManifest()).Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("hello")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("""{"id":{"a":1}}""")]
    [InlineData("""{"target":[]}""")]
    [InlineData("""{"id":"https://example.org/canvas","type":"Canvas"}""")]
    [InlineData("""{"id":"file:///c:/secret.json","type":"Manifest"}""")]
    [InlineData("file:///c:/secret.json")]
    [InlineData(@"C:\secret.json")]
    [InlineData("https://viewer.example.org/?iiif-content=abcde")]
    public void TryParse_SomethingElse_ReturnsFalse(string? text)
    {
        ContentLink.TryParse(text, out var link).Should().BeFalse();
        link.Should().BeNull();
    }

    [Theory]
    [InlineData("https://v.org", "https://v.org?iiif-content=X")]
    [InlineData("https://v.org/?a=b", "https://v.org/?a=b&iiif-content=X")]
    [InlineData("https://v.org/?", "https://v.org/?iiif-content=X")]
    [InlineData("https://v.org/#top", "https://v.org/?iiif-content=X#top")]
    public void ToUrl_ViewerAddress_GetsTheParameter(string viewer, string expected)
    {
        ContentLink.Create(CreateManifest(), Part).ToUrl(viewer).Should().Be(expected.Replace("X", Encoded()));
    }

    [Theory]
    [InlineData("https://example.org/manifest#1")]
    [InlineData("https://example.org/کتاب")]
    public void FindTarget_UnusualCanvasId_IsFound(string id)
    {
        var manifest = new Manifest(ManifestId, new Label("Book")).AddItem(new Canvas("https://example.org/manifest", new Label("1"), 10, 10)).AddItem(new Canvas(id, new Label("2"), 1000, 1000));
        var target = new CanvasTarget(id, new ContentRegion(1, 2, 3.5, 4));

        ContentLink.TryParse(ContentLink.Create(manifest, target).Encode(), out var link).Should().BeTrue();

        link!.FindTarget(manifest).Should().Be(target);
    }

    [Theory]
    [InlineData("xywh=1,2,3")]
    [InlineData("xywh=1,2,0,4")]
    [InlineData("xywh=a,2,3,4")]
    [InlineData("t=10")]
    public void FindTarget_InvalidRegion_IsTheWholeCanvas(string fragment)
    {
        ContentLink.TryParse($$"""{"id":"{{CanvasId}}#{{fragment}}","type":"Canvas","partOf":"{{ManifestId}}"}""", out var link).Should().BeTrue();

        link!.FindTarget(CreateManifest()).Should().Be(new CanvasTarget(CanvasId, null));
    }

    // The canvas has 1000 x 2000 units and the image 500 x 1000 pixels.
    [Theory]
    [InlineData(3, "level2", 100, 200, 300, 400, "50,100,150,200/max")]
    [InlineData(2, "level1", 100, 200, 300, 400, "50,100,150,200/full")]
    [InlineData(3, "level2", 101, 201, 1, 1, "50,100,1,1/max")]
    [InlineData(3, "level2", 900, 1900, 500, 500, "450,950,50,50/max")]
    [InlineData(3, "level2", 0, 0, 1000, 2000, "full/max")]
    public async Task GetUrlsAsync_Part_IsInPixelsOfTheImage(int version, string level, double x, double y, double width, double height, string expected)
    {
        var info = new Info($$"""{ "@context": "http://iiif.io/api/image/{{version}}/context.json", "id": "https://example.org/image", "@id": "https://example.org/image", "profile": "{{level}}", "width": 500, "height": 1000 }""");

        var urls = await RegionImage.GetUrlsAsync(CreateManifest(Image(version, level)), new CanvasTarget(CanvasId, new ContentRegion(x, y, width, height)), info);

        urls.Should().Equal($"https://example.org/image/{expected}/0/default.jpg");
        info.Requests.Should().Equal("https://example.org/image/info.json");
    }

    [Fact]
    public async Task GetUrlsAsync_ManifestSaysEnough_RequestsNothing()
    {
        var info = new Info("");
        var image = new ImageResource("https://example.org/image.jpg", ImageFormat.Jpg)
            .AddService(new Service("http://iiif.io/api/image/3/context.json", "https://example.org/image", "level2").SetWidth(1000).SetHeight(2000));

        var urls = await RegionImage.GetUrlsAsync(CreateManifest(image), Part, info);

        urls.Should().Equal("https://example.org/image/100,200,300,400/max/0/default.jpg");
        info.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task GetUrlsAsync_ImageOnPartOfTheCanvas_CountsFromItsCorner()
    {
        var info = new Info("""{ "@context": "http://iiif.io/api/image/3/context.json", "id": "https://example.org/image", "profile": "level2", "width": 100, "height": 100 }""");
        var canvas = new Canvas(CanvasId, new Label("1"), 2000, 1000)
            .AddAnnotation(new Annotation("https://example.org/a", Image(3, "level2"), CanvasId + "#xywh=200,300,100,100"))
            .AddAnnotation(new Annotation("https://example.org/b", Image(3, "level2"), CanvasId + "#xywh=800,800,100,100"));

        var urls = await RegionImage.GetUrlsAsync(new Manifest(ManifestId, new Label("Book")).AddItem(canvas), Part, info);

        urls.Should().Equal("https://example.org/image/full/max/0/default.jpg");
    }

    [Fact]
    public async Task GetUrlsAsync_ServerThatCannotCut_ReturnsNothing()
    {
        var info = new Info("""{ "@context": "http://iiif.io/api/image/3/context.json", "id": "https://example.org/image", "profile": "level0", "width": 100, "height": 100 }""");

        (await RegionImage.GetUrlsAsync(CreateManifest(Image(3, "level0")), Part, info)).Should().BeEmpty();
        (await RegionImage.GetUrlsAsync(CreateManifest(new ImageResource("https://example.org/image.jpg", ImageFormat.Jpg)), Part, info)).Should().BeEmpty();
    }

    [Fact]
    public void Citation_Should_UseTheLanguageOfTheUser_AndRemoveMarkup()
    {
        var manifest = CreateManifest()
            .AddLabel(new Label("کتاب", "fa"))
            .SetRequiredStatement(new RequiredStatement(new Label("Attribution"), new Description("<p>Library &amp;\n<b>Archive</b></p>")))
            .SetRights(Rights.CcBy);

        var citation = Citation.Create(manifest, Part, "https://v.org", CultureInfo.GetCultureInfo("fa-IR"));

        citation.Should().Be(new Citation("کتاب", "12r", "Library & Archive", Rights.CcBy.Value, "https://v.org"));
        citation.ToString().Should().Be($"کتاب, 12r. Library & Archive. {Rights.CcBy.Value}. https://v.org");
    }

    [Fact]
    public void Citation_WithoutDetails_IsOnlyWhatThereIs()
    {
        Citation.Create(CreateManifest(), Part, "https://v.org", CultureInfo.GetCultureInfo("de")).ToString().Should().Be("Book, 12r. https://v.org");
    }

    private static ContentStateTarget Target()
    {
        return new ContentStateTarget($"{CanvasId}#xywh=100,200,300,400", "Canvas").SetPartOf(ManifestId);
    }

    private static string Encoded()
    {
        return ContentStateCodec.Encode(Target());
    }

    private static ImageResource Image(int version, string level)
    {
        return new ImageResource("https://example.org/image.jpg", ImageFormat.Jpg)
            .AddService(new Service($"http://iiif.io/api/image/{version}/context.json", "https://example.org/image", level));
    }

    private static Manifest CreateManifest(ImageResource? image = null)
    {
        var canvas = new Canvas(CanvasId, new Label("12r"), 2000, 1000);
        if (image is not null) canvas.AddAnnotation(new Annotation("https://example.org/a", image, CanvasId));
        return new Manifest(ManifestId, new Label("Book", "en")).AddItem(canvas);
    }

    private sealed class Info(string json) : IImageInfoProvider
    {
        public List<string> Requests { get; } = [];

        public Task<string> GetInfoJsonAsync(string url, CancellationToken cancellationToken = default)
        {
            Requests.Add(url);
            return Task.FromResult(json);
        }
    }
}
