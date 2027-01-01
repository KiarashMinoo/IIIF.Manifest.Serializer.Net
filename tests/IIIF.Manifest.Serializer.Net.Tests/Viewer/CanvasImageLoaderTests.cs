using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Shared.Selectors;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Tests.Viewer;

public class CanvasImageLoaderTests
{
    private static ImageResource Image(string name)
    {
        return new ImageResource($"https://example.org/{name}.jpg", ImageFormat.Jpg);
    }

    private static ImageResource ImageWithService(string name)
    {
        return Image(name).AddService(new Service("http://iiif.io/api/image/3/context.json", $"https://example.org/{name}", "level2"));
    }

    private static CanvasNavigator CreateNavigator(params (ImageResource Image, AnnotationTarget Target)[] pages)
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("m"));
        for (var i = 0; i < pages.Length; i++)
            manifest.AddItem(new Canvas($"c{i}", new Label($"{i}"), 200, 100).AddAnnotation(new Annotation($"a{i}", pages[i].Image, pages[i].Target)));

        return new CanvasNavigator(manifest, layoutMode: CanvasLayoutMode.Continuous);
    }

    [Fact]
    public async Task LoadAsync_Should_PlaceImagesInTheView()
    {
        var navigator = CreateNavigator(
            (ImageWithService("a"), "c0"),
            (Image("b"), "c1#xywh=10,20,30,40"),
            (Image("c"), new AnnotationTarget("c2").SetSelector(FragmentSelector.ForRegion(0, 0, 50, 50))));

        var images = await new CanvasImageLoader(new TileSourceResolver(new FakeInfoProvider())).LoadAsync(navigator.CurrentView!.Canvases);

        images.Images.Select(x => x.Source.Id).Should().Equal("https://example.org/a", "https://example.org/b.jpg", "https://example.org/c.jpg");
        images.Images.Select(x => x.Bounds).Should().Equal(new ContentRegion(0, 0, 100, 200), new ContentRegion(110, 20, 30, 40), new ContentRegion(200, 0, 50, 50));
    }

    [Fact]
    public async Task LoadAsync_Should_UseWhatPreloadFetched()
    {
        var provider = new FakeInfoProvider();
        var loader = new CanvasImageLoader(new TileSourceResolver(provider));
        var navigator = CreateNavigator((ImageWithService("a"), "c0"), (ImageWithService("b"), "c1"));

        loader.Preload(navigator.GetAdjacentCanvases());
        provider.Urls.Should().Equal("https://example.org/b/info.json");

        var first = await loader.LoadAsync(navigator.CurrentView!.Canvases);
        var second = await loader.LoadAsync(navigator.CurrentView!.Canvases);

        provider.Urls.Should().HaveCount(2);
        second.Images[1].Source.Should().BeSameAs(first.Images[1].Source, "the renderer's cache depends on it");
    }

    [Fact]
    public async Task LoadAsync_Should_NoticeChangesOfTheCanvas_AndKeepTheOtherImages()
    {
        var provider = new FakeInfoProvider();
        var loader = new CanvasImageLoader(new TileSourceResolver(provider));
        var canvases = CreateNavigator((ImageWithService("a"), "c0")).CurrentView!.Canvases;
        var first = await loader.LoadAsync(canvases);

        canvases[0].Canvas.AddAnnotation(new Annotation("b", Image("b"), "c0#xywh=10,20,30,40"));
        var second = await loader.LoadAsync(canvases);

        second.Images.Select(x => x.Source.Id).Should().Equal("https://example.org/a", "https://example.org/b.jpg");
        second.Images[0].Source.Should().BeSameAs(first.Images[0].Source, "the renderer's cache depends on it");
        provider.Urls.Should().ContainSingle();
    }

    [Fact]
    public async Task LoadAsync_Should_ReportFailuresAndRetryThem()
    {
        var provider = new FakeInfoProvider { Failure = new HttpRequestException("offline") };
        var loader = new CanvasImageLoader(new TileSourceResolver(provider));
        var canvases = CreateNavigator((ImageWithService("a"), "c0")).CurrentView!.Canvases;

        loader.Preload(canvases);
        await loader.Awaiting(x => x.LoadAsync(canvases)).Should().ThrowAsync<HttpRequestException>();

        provider.Failure = null;
        (await loader.LoadAsync(canvases)).Images.Should().ContainSingle();
    }

    [Fact]
    public async Task LoadAsync_Should_StopWaitingWithoutAbortingTheRequest_WhenCanceled()
    {
        var gate = new TaskCompletionSource();
        var provider = new FakeInfoProvider { Gate = gate.Task };
        var loader = new CanvasImageLoader(new TileSourceResolver(provider));
        var canvases = CreateNavigator((ImageWithService("a"), "c0")).CurrentView!.Canvases;
        using var cancellation = new CancellationTokenSource();

        var canceled = loader.LoadAsync(canvases, cancellation.Token);
        var other = loader.LoadAsync(canvases);
        await cancellation.CancelAsync();

        await canceled.Awaiting(x => x).Should().ThrowAsync<OperationCanceledException>();
        gate.SetResult();
        (await other).Images.Should().ContainSingle();
        provider.Urls.Should().ContainSingle();
    }

    [Fact]
    public void FromImageFile_Should_CreateASourceWithTheFileAsItsOnlyRendition()
    {
        var source = ImageTileSource.FromImageFile("https://example.org/a.png", new PixelSize(300, 200));

        source.IsTiled.Should().BeFalse();
        source.Version.Should().BeNull();
        source.ComplianceLevel.Should().BeNull();
        source.SelectRendition(0.1).Should().Be(new ImageRendition(new PixelSize(300, 200), "https://example.org/a.png"));
        FluentActions.Invoking(() => ImageTileSource.FromImageFile("", new PixelSize(1, 1))).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => ImageTileSource.FromImageFile("a", default)).Should().Throw<ArgumentOutOfRangeException>();
    }

    private sealed class FakeInfoProvider : IImageInfoProvider
    {
        public List<string> Urls { get; } = [];
        public Exception? Failure { get; set; }
        public Task Gate { get; init; } = Task.CompletedTask;

        public async Task<string> GetInfoJsonAsync(string url, CancellationToken cancellationToken = default)
        {
            Urls.Add(url);
            await Gate;
            if (Failure is not null) throw Failure;
            return $$"""
                     {
                       "@context": "http://iiif.io/api/image/3/context.json", "id": "{{url.Replace("/info.json", "")}}", "type": "ImageService3",
                       "protocol": "http://iiif.io/api/image", "profile": "level2", "width": 1000, "height": 2000, "tiles": [{ "width": 512, "scaleFactors": [1, 2] }]
                     }
                     """;
        }
    }
}
