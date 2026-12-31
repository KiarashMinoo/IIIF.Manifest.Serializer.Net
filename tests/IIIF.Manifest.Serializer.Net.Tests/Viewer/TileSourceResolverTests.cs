using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Choice;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Shared.Content.Resources;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Tests.Viewer;

public class TileSourceResolverTests
{
    private const string Id = "https://example.org/iiif/page1";

    private const string InfoJson = $$"""
                                      {
                                        "@context": "http://iiif.io/api/image/2/context.json", "@id": "{{Id}}", "protocol": "http://iiif.io/api/image",
                                        "width": 6000, "height": 4000, "tiles": [{ "width": 256, "scaleFactors": [1, 2] }],
                                        "profile": ["http://iiif.io/api/image/2/level1.json", { "formats": ["png"] }]
                                      }
                                      """;

    private static Service CreateService(string id = Id)
    {
        return new Service("http://iiif.io/api/image/3/context.json", id, "level2");
    }

    [Fact]
    public async Task ResolveAsync_Should_NotFetch_WhenTheEmbeddedServiceIsComplete()
    {
        var handler = new StubHandler(HttpStatusCode.OK, InfoJson);
        var service = CreateService().SetWidth(6000).SetHeight(4000).AddTile(new Tile().SetWidth(512).AddScaleFactor(1));

        var source = await CreateResolver(handler).ResolveAsync(service);

        handler.Requests.Should().BeEmpty();
        source.Levels.Should().ContainSingle().Which.TileSize.Width.Should().Be(512);
    }

    [Fact]
    public async Task ResolveAsync_Should_FetchInfoJson_WhenTheEmbeddedServiceIsAbbreviated()
    {
        var handler = new StubHandler(HttpStatusCode.OK, InfoJson);

        var source = await CreateResolver(handler).ResolveAsync(CreateService(Id + "/"));

        handler.Requests.Should().Equal($"{Id}/info.json");
        source.Version.Should().Be(ImageApiVersion.V2);
        source.Size.Should().Be(new PixelSize(6000, 4000));
        source.Levels.Should().HaveCount(2);
    }

    [Fact]
    public void RequiresInfoJson_Should_BeTrue_WhenNeitherTilesNorSizesAreListed()
    {
        var service = CreateService().SetWidth(6000).SetHeight(4000);

        TileSourceResolver.RequiresInfoJson(service).Should().BeTrue();
        TileSourceResolver.RequiresInfoJson(service.AddSize(new Size(600, 400))).Should().BeFalse();
    }

    [Fact]
    public async Task ResolveAsync_Should_SurfaceHttpFailures()
    {
        var resolver = CreateResolver(new StubHandler(HttpStatusCode.Unauthorized, ""));

        await resolver.Invoking(x => x.ResolveAsync(CreateService())).Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public void GetPaintedImages_Should_FindServicesInEveryBodyShape()
    {
        var canvas = new Canvas("https://example.org/canvas", new Label("c"), 4000, 6000)
            .AddAnnotation(Paint("direct", Image("direct").AddService(CreateService("https://example.org/direct"))))
            .AddAnnotation(Paint("specific", new SpecificResource(Image("specific").AddService(CreateService("https://example.org/specific")))))
            .AddAnnotation(Paint("choice", new Choice([
                Image("first").AddService(CreateService("https://example.org/first")),
                Image("second").AddService(CreateService("https://example.org/second"))
            ])))
            .AddAnnotation(Paint("plain", Image("plain")))
            .AddAnnotation(Paint("comment", Image("comment")).SetMotivation("commenting"));

        var images = canvas.GetPaintedImages();

        images.Select(x => x.Service?.Id).Should().Equal("https://example.org/direct", "https://example.org/specific", "https://example.org/first", null);
        images[0].Annotation.Id.Should().Be("https://example.org/annotation/direct");
    }

    [Fact]
    public void GetPaintedImages_Should_PreferTheNewestImageServiceAndIgnoreOthers()
    {
        var image = Image("a")
            .AddService(new Service("http://iiif.io/api/annex/services/physdim/1/context.json", "https://example.org/physdim", "http://iiif.io/api/annex/services/physdim"))
            .AddService(new Service("http://iiif.io/api/image/2/context.json", "https://example.org/v2", "http://iiif.io/api/image/2/level2.json"))
            .AddService(CreateService("https://example.org/v3"));

        var canvas = new Canvas("https://example.org/canvas", new Label("c"), 4000, 6000).AddAnnotation(Paint("a", image));

        canvas.GetPaintedImages().Should().ContainSingle().Which.Service!.Id.Should().Be("https://example.org/v3");
    }

    private static ImageResource Image(string name)
    {
        return new ImageResource($"https://example.org/{name}.jpg", ImageFormat.Jpg);
    }

    private static Annotation Paint(string name, IBaseResource body)
    {
        return new Annotation($"https://example.org/annotation/{name}", body, new AnnotationTarget("https://example.org/canvas"));
    }

    private static TileSourceResolver CreateResolver(HttpMessageHandler handler)
    {
        return new TileSourceResolver(new HttpImageInfoProvider(new HttpClient(handler)));
    }

    private sealed class StubHandler(HttpStatusCode statusCode, string content) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(statusCode) { Content = new StringContent(content) });
        }
    }
}
