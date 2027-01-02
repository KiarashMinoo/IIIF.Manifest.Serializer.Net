using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Tests.Viewer;

public partial class ImageRendererTests
{
    private const int TileBytes = 100 * 100 * 4;

    // 400x400 in tiles of 100: 4x4 tiles at full resolution, 2x2 at half, 1 at a quarter.
    private static ImageTileSource CreateSource(string id = "https://example.org/iiif/page1", string extra = """, "tiles": [{ "width": 100, "scaleFactors": [1, 2, 4] }]""")
    {
        return ImageTileSource.FromInfoJson($$"""
                                              {
                                                "@context": "http://iiif.io/api/image/3/context.json", "id": "{{id}}", "type": "ImageService3",
                                                "protocol": "http://iiif.io/api/image", "profile": "level0", "width": 400, "height": 400{{extra}}
                                              }
                                              """);
    }

    private static ImageRenderer CreateRenderer(IImageDataProvider provider, ImageTileSource source, ImageRendererOptions? options = null)
    {
        var renderer = new ImageRenderer(provider, options);
        renderer.SetImages([new PlacedImage(source)]);
        return renderer;
    }

    private static SKBitmap Render(ImageRenderer renderer, Viewport viewport)
    {
        var bitmap = new SKBitmap((int)viewport.Width, (int)viewport.Height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);
        renderer.Render(canvas, viewport);
        return bitmap;
    }

    private static async Task<SKBitmap> RenderCompletely(ImageRenderer renderer, Viewport viewport)
    {
        Render(renderer, viewport).Dispose();
        await WaitUntil(() => !renderer.IsLoading);
        return Render(renderer, viewport);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition()) await Task.Delay(5, timeout.Token);
    }

    [Fact]
    public async Task Render_Should_RequestOnlyTheVisibleTilesOfTheCurrentLevel()
    {
        var provider = new FakeProvider();
        using var renderer = CreateRenderer(provider, CreateSource());

        using var bitmap = await RenderCompletely(renderer, new Viewport(150, 50, 1, 100, 40));

        provider.Regions.Should().BeEquivalentTo("100,0,100,100", "200,0,100,100");
    }

    [Fact]
    public async Task Render_Should_DrawTilesWhereTheyBelong_WithoutGaps()
    {
        var provider = new FakeProvider();
        using var renderer = CreateRenderer(provider, CreateSource());

        // A fractional scale puts the tile edges between pixels.
        using var bitmap = await RenderCompletely(renderer, new Viewport(-10, -10, 0.77, 330, 330));

        bitmap.GetPixel(2, 2).Should().Be(SKColors.Black, "that is outside the image");
        bitmap.GetPixel(50, 50).Should().Be(FakeProvider.ColorOf(0, 0));
        bitmap.GetPixel(300, 50).Should().Be(FakeProvider.ColorOf(300, 0));
        bitmap.GetPixel(50, 300).Should().Be(FakeProvider.ColorOf(0, 300));
        Enumerable.Range(10, 300).Select(x => bitmap.GetPixel(x, 50)).Should().NotContain(SKColors.Black);
    }

    [Fact]
    public async Task Render_Should_NotRequestCachedTilesAgain()
    {
        var provider = new FakeProvider();
        using var renderer = CreateRenderer(provider, CreateSource());
        var viewport = new Viewport(0, 0, 1, 200, 200);

        using var first = await RenderCompletely(renderer, viewport);
        using var second = await RenderCompletely(renderer, viewport);

        provider.Urls.Should().HaveCount(4);
        renderer.CacheSizeInBytes.Should().Be(4 * TileBytes);
    }

    [Fact]
    public async Task Render_Should_FillInWithOtherLevels_WhileTilesAreLoading()
    {
        var provider = new FakeProvider();
        using var renderer = CreateRenderer(provider, CreateSource());
        using var overview = await RenderCompletely(renderer, new Viewport(0, 0, 0.25, 100, 100));
        provider.Block();

        using var zoomedIn = Render(renderer, new Viewport(300, 300, 1, 100, 100));

        zoomedIn.GetPixel(50, 50).Should().Be(FakeProvider.ColorOf(0, 0), "the only tile of the overview covers the whole image");
    }

    [Fact]
    public async Task Render_Should_EvictTheLeastRecentlyUsedTiles_WhenTheBudgetIsExceeded()
    {
        var provider = new FakeProvider();
        using var renderer = CreateRenderer(provider, CreateSource(), new ImageRendererOptions { CacheBudgetInBytes = 2 * TileBytes });
        var a = new Viewport(0, 0, 1, 100, 100);
        var b = new Viewport(100, 0, 1, 100, 100);
        var c = new Viewport(200, 0, 1, 100, 100);

        foreach (var viewport in new[] { a, b, a, c, a, b }) (await RenderCompletely(renderer, viewport)).Dispose();

        provider.Regions.Should().Equal("0,0,100,100", "100,0,100,100", "200,0,100,100", "100,0,100,100");
        renderer.CacheSizeInBytes.Should().Be(2 * TileBytes);
    }

    [Fact]
    public async Task Render_Should_LoadOnlyTheCentralTiles_WhenTheVisibleOnesExceedTheBudget()
    {
        var provider = new FakeProvider();
        using var renderer = CreateRenderer(provider, CreateSource(), new ImageRendererOptions { CacheBudgetInBytes = 4 * TileBytes });
        var viewport = new Viewport(0, 0, 1, 400, 400);

        using var first = await RenderCompletely(renderer, viewport);
        using var second = await RenderCompletely(renderer, viewport);

        provider.Regions.Should().BeEquivalentTo("100,100,100,100", "200,100,100,100", "100,200,100,100", "200,200,100,100");
    }

    [Fact]
    public async Task Render_Should_LimitConcurrentLoads()
    {
        var provider = new FakeProvider();
        provider.Block();
        using var renderer = CreateRenderer(provider, CreateSource(), new ImageRendererOptions { MaxConcurrentLoads = 3 });

        Render(renderer, new Viewport(0, 0, 1, 400, 400)).Dispose();
        await WaitUntil(() => provider.Urls.Count == 3);
        provider.Unblock();
        await WaitUntil(() => !renderer.IsLoading);

        provider.Urls.Should().HaveCount(16);
        provider.MaxConcurrency.Should().BeLessThanOrEqualTo(3);
    }

    [Fact]
    public async Task Render_Should_CancelLoadsThatAreNoLongerVisible()
    {
        var provider = new FakeProvider();
        provider.Block();
        using var renderer = CreateRenderer(provider, CreateSource());
        var failures = 0;
        renderer.LoadFailed += (_, _) => failures++;

        Render(renderer, new Viewport(0, 0, 1, 100, 100)).Dispose();
        await WaitUntil(() => provider.Urls.Count == 1);
        Render(renderer, new Viewport(300, 300, 1, 100, 100)).Dispose();
        await WaitUntil(() => provider.Canceled == 1);
        provider.Unblock();
        await WaitUntil(() => !renderer.IsLoading);

        provider.Regions.Should().Equal("0,0,100,100", "300,300,100,100");
        renderer.CacheSizeInBytes.Should().Be(TileBytes);
        failures.Should().Be(0);
    }

    [Fact]
    public async Task RepaintNeeded_Should_BeRaisedForEveryTile()
    {
        using var renderer = CreateRenderer(new FakeProvider(), CreateSource());
        var count = 0;
        renderer.RepaintNeeded += (_, _) => Interlocked.Increment(ref count);

        Render(renderer, new Viewport(0, 0, 1, 200, 200)).Dispose();

        await WaitUntil(() => Volatile.Read(ref count) == 4);
    }

    [Fact]
    public async Task Render_Should_LoadFromOtherServers_WhileOneKeepsItWaiting()
    {
        var provider = new FakeProvider { BlockedServer = "slow.example.org" };
        provider.Block();
        var bounds = new ContentRegion(0, 0, 400, 400);
        using var renderer = new ImageRenderer(provider, new ImageRendererOptions { MaxConcurrentLoads = 2 });
        renderer.SetImages([
            new PlacedImage(CreateSource("https://slow.example.org/iiif/1"), bounds),
            new PlacedImage(CreateSource("https://fast.example.org/iiif/1"), bounds)
        ]);

        Render(renderer, new Viewport(0, 0, 1, 400, 400)).Dispose();
        await WaitUntil(() => provider.Urls.Count(x => x.Contains("fast")) == 16);

        provider.Urls.Count(x => x.Contains("slow")).Should().Be(2);
        provider.Unblock();
        await WaitUntil(() => !renderer.IsLoading);
        provider.Urls.Should().HaveCount(32);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoadFailed_Should_BeRaisedOnce_UntilRetried(bool undecodable)
    {
        var provider = new FakeProvider { Failure = undecodable ? null : new HttpRequestException("offline"), ReturnGarbage = undecodable };
        var source = CreateSource();
        using var renderer = CreateRenderer(provider, source);
        var failures = new ConcurrentQueue<ImageLoadFailedEventArgs>();
        renderer.LoadFailed += (_, args) => failures.Enqueue(args);
        var viewport = new Viewport(0, 0, 1, 100, 100);

        using var first = await RenderCompletely(renderer, viewport);
        using var second = await RenderCompletely(renderer, viewport);
        await WaitUntil(() => !failures.IsEmpty);

        provider.Urls.Should().ContainSingle();
        var failure = failures.Should().ContainSingle().Which;
        failure.Source.Should().BeSameAs(source);
        failure.Url.Should().Be(provider.Urls.Single());

        provider.Failure = null;
        provider.ReturnGarbage = false;
        renderer.RetryFailed();
        using var third = await RenderCompletely(renderer, viewport);
        third.GetPixel(50, 50).Should().Be(FakeProvider.ColorOf(0, 0));
    }

    [Fact]
    public async Task Render_Should_PickARendition_WhenTheImageIsNotTiled()
    {
        var provider = new FakeProvider();
        using var renderer = CreateRenderer(provider, CreateSource(extra: """, "sizes": [{ "width": 100, "height": 100 }, { "width": 200, "height": 200 }]"""));

        using var bitmap = await RenderCompletely(renderer, new Viewport(0, 0, 0.5, 200, 200));

        provider.Urls.Should().ContainSingle().Which.Should().EndWith("/full/200,200/0/default.jpg");
        bitmap.GetPixel(199, 199).Should().Be(FakeProvider.ColorOf(0, 0));
    }

    [Fact]
    public async Task Render_Should_ScaleImagesToTheirBounds()
    {
        var provider = new FakeProvider();
        using var renderer = new ImageRenderer(provider);
        // Two 400 px images side by side on a canvas of 200x100 units, shown at one unit per pixel.
        renderer.SetImages([
            new PlacedImage(CreateSource(), new ContentRegion(0, 0, 100, 100)),
            new PlacedImage(CreateSource("https://example.org/iiif/page2"), new ContentRegion(100, 0, 100, 100))
        ]);

        using var bitmap = await RenderCompletely(renderer, new Viewport(0, 0, 1, 200, 100));

        provider.Urls.Should().BeEquivalentTo(
            "https://example.org/iiif/page1/full/100,100/0/default.jpg",
            "https://example.org/iiif/page2/full/100,100/0/default.jpg");
        bitmap.GetPixel(199, 99).Should().NotBe(SKColors.Black);
    }

    [Fact]
    public async Task Render_Should_DrawAPlainImageFile_WhateverItsStatedSize()
    {
        const string url = "https://example.org/photo/full/20,10/0/default.jpg"; // the fake server makes it 20x10
        var provider = new FakeProvider();
        using var renderer = new ImageRenderer(provider);
        renderer.SetImages([new PlacedImage(ImageTileSource.FromImageFile(url, new PixelSize(4000, 3000)), new ContentRegion(10, 10, 80, 40))]);

        using var bitmap = await RenderCompletely(renderer, new Viewport(0, 0, 1, 100, 100));

        provider.Urls.Should().Equal(url);
        bitmap.GetPixel(11, 11).Should().Be(FakeProvider.ColorOf(0, 0));
        bitmap.GetPixel(88, 48).Should().Be(FakeProvider.ColorOf(0, 0));
        bitmap.GetPixel(92, 30).Should().Be(SKColors.Black);
        bitmap.GetPixel(50, 52).Should().Be(SKColors.Black);
    }

    [Theory]
    [InlineData(1, "red blue / green yellow")]
    [InlineData(2, "blue red / yellow green")]
    [InlineData(3, "yellow green / blue red")]
    [InlineData(4, "green yellow / red blue")]
    [InlineData(5, "red green / blue yellow")]
    [InlineData(6, "green red / yellow blue")]
    [InlineData(7, "yellow blue / green red")]
    [InlineData(8, "blue yellow / red green")]
    public async Task Render_Should_TurnPhotos_AsTheirExifDataSays(byte orientation, string expected)
    {
        var (width, height) = orientation < 5 ? (80, 40) : (40, 80);
        using var renderer = new ImageRenderer(new PhotoProvider(orientation));
        renderer.SetImages([new PlacedImage(ImageTileSource.FromImageFile("https://example.org/photo.jpg", new PixelSize(width, height)), new ContentRegion(0, 0, width, height))]);

        using var bitmap = await RenderCompletely(renderer, new Viewport(0, 0, 1, width, height));

        var (x, y) = (width / 4, height / 4);
        $"{GetName(x, y)} {GetName(3 * x, y)} / {GetName(x, 3 * y)} {GetName(3 * x, 3 * y)}".Should().Be(expected);

        string GetName(int column, int row)
        {
            var color = bitmap.GetPixel(column, row);
            return (color.Red > 128, color.Green > 128, color.Blue > 128) switch
            {
                (true, false, false) => "red",
                (false, true, false) => "green",
                (false, false, true) => "blue",
                (true, true, false) => "yellow",
                _ => color.ToString()
            };
        }
    }

    [Fact]
    public async Task Render_Should_DrawNothing_WhenTheViewportIsEmpty()
    {
        var provider = new FakeProvider();
        using var renderer = CreateRenderer(provider, CreateSource());
        using var bitmap = new SKBitmap(10, 10);
        using var canvas = new SKCanvas(bitmap);

        renderer.Render(canvas, default);
        await Task.Yield();

        renderer.IsLoading.Should().BeFalse();
    }

    [Fact]
    public async Task ClearCache_Should_ReleaseTheTiles_AndLoadThemAgain()
    {
        var provider = new FakeProvider();
        using var renderer = CreateRenderer(provider, CreateSource());
        var viewport = new Viewport(0, 0, 1, 100, 100);
        using var first = await RenderCompletely(renderer, viewport);

        renderer.ClearCache();

        renderer.CacheSizeInBytes.Should().Be(0);
        using var second = await RenderCompletely(renderer, viewport);
        provider.Urls.Should().HaveCount(2);
    }

    [Fact]
    public async Task Dispose_Should_CancelLoads()
    {
        var provider = new FakeProvider();
        provider.Block();
        using var renderer = CreateRenderer(provider, CreateSource());
        Render(renderer, new Viewport(0, 0, 1, 200, 200)).Dispose();
        await WaitUntil(() => provider.Urls.Count == 4);

        renderer.Dispose();

        await WaitUntil(() => provider.Canceled == 4);
        renderer.CacheSizeInBytes.Should().Be(0);
        renderer.Invoking(x => x.SetImages([])).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void SetImages_Should_RejectBoundsWithoutASize()
    {
        using var renderer = new ImageRenderer(new FakeProvider());

        renderer.Invoking(x => x.SetImages([new PlacedImage(CreateSource(), default)])).Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task HttpImageDataProvider_Should_ReturnTheBody_AndThrowOnErrors()
    {
        using var client = new HttpClient(new StubHandler());
        var provider = new HttpImageDataProvider(client);

        (await provider.GetImageDataAsync("https://example.org/ok")).Should().Equal(1, 2, 3);
        await provider.Awaiting(x => x.GetImageDataAsync("https://example.org/missing")).Should().ThrowAsync<HttpRequestException>();
    }

    /// <summary>Answers with images of the requested size in a color that depends on the requested region.</summary>
    private sealed partial class FakeProvider : IImageDataProvider
    {
        private volatile TaskCompletionSource? _gate;
        private int _canceled;
        private int _running;
        private int _maxConcurrency;

        public ConcurrentQueue<string> Urls { get; } = new();
        public IEnumerable<string> Regions => Urls.Select(x => x.Split('/')[^4]);
        public int Canceled => Volatile.Read(ref _canceled);
        public int MaxConcurrency => Volatile.Read(ref _maxConcurrency);
        public Exception? Failure { get; set; }

        /// <summary>The only server that <see cref="Block" /> affects, or null for all.</summary>
        public string? BlockedServer { get; init; }

        public bool ReturnGarbage { get; set; }

        public static SKColor ColorOf(int x, int y)
        {
            return new SKColor((byte)(100 + x / 4), (byte)(100 + y / 4), 50);
        }

        public void Block()
        {
            _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public void Unblock()
        {
            _gate!.SetResult();
        }

        public async Task<byte[]> GetImageDataAsync(string url, CancellationToken cancellationToken = default)
        {
            var running = Interlocked.Increment(ref _running);
            InterlockedMax(ref _maxConcurrency, running);
            Urls.Enqueue(url);
            try
            {
                if (_gate is { } gate && (BlockedServer is null || url.Contains(BlockedServer))) await gate.Task.WaitAsync(cancellationToken);
                if (Failure is not null) throw Failure;
                return ReturnGarbage ? [1, 2, 3] : CreateImage(url);
            }
            catch (OperationCanceledException)
            {
                Interlocked.Increment(ref _canceled);
                throw;
            }
            finally
            {
                Interlocked.Decrement(ref _running);
            }
        }

        private static void InterlockedMax(ref int target, int value)
        {
            int current;
            while ((current = Volatile.Read(ref target)) < value) Interlocked.CompareExchange(ref target, value, current);
        }

        private static byte[] CreateImage(string url)
        {
            var match = RequestPattern().Match(url);
            var x = match.Groups["x"].Success ? int.Parse(match.Groups["x"].Value) : 0;
            var y = match.Groups["y"].Success ? int.Parse(match.Groups["y"].Value) : 0;
            using var bitmap = new SKBitmap(int.Parse(match.Groups["w"].Value), int.Parse(match.Groups["h"].Value));
            bitmap.Erase(ColorOf(x, y));
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }

        [GeneratedRegex(@"/(full|(?<x>\d+),(?<y>\d+),\d+,\d+)/(?<w>\d+),(?<h>\d+)/0/default\.jpg$")]
        private static partial Regex RequestPattern();
    }

    /// <summary>Returns a JPEG file of 80 x 40 pixels with four colors and an Exif orientation.</summary>
    private sealed class PhotoProvider(byte orientation) : IImageDataProvider
    {
        public Task<byte[]> GetImageDataAsync(string url, CancellationToken cancellationToken = default)
        {
            using var bitmap = new SKBitmap(80, 40);
            bitmap.Erase(SKColors.Red);
            bitmap.Erase(SKColors.Blue, new SKRectI(40, 0, 80, 20));
            bitmap.Erase(SKColors.Lime, new SKRectI(0, 20, 40, 40));
            bitmap.Erase(SKColors.Yellow, new SKRectI(40, 20, 80, 40));
            using var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 100);
            var jpeg = data.ToArray();

            byte[] exif =
            [
                0xFF, 0xE1, 0, 34, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0, (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8,
                0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, orientation, 0, 0, 0, 0, 0, 0
            ];
            return Task.FromResult<byte[]>([.. jpeg[..2], .. exif, .. jpeg[2..]]);
        }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(request.RequestUri!.AbsolutePath == "/ok"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
