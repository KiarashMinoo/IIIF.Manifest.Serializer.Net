using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.ImageServer;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;
using SkiaSharp;
using Service = IIIF.Manifests.Serializer.Properties.Services.Service;
using ViewerImageSource = IIIF.Manifests.Serializer.Viewer.ImageTileSource;

namespace IIIF.Manifests.Serializer.Tests.ImageServer;

/// <summary>Through a real web server, because the encoding of addresses matters.</summary>
public sealed class ImageServerTests : IAsyncLifetime
{
    private const int Width = 301;
    private const int Height = 203;

    private readonly string _outside = Directory.CreateTempSubdirectory().FullName;
    private readonly HttpClient _client = new(new SocketsHttpHandler { AllowAutoRedirect = false });
    private readonly List<WebApplication> _applications = [];
    private string _folder = "";

    public async Task InitializeAsync()
    {
        _folder = Directory.CreateDirectory(Path.Join(_outside, "images")).FullName;
        Directory.CreateDirectory(Path.Join(_folder, "book"));
        using var gradient = CreateGradient();
        Save(gradient, "page.png", SKEncodedImageFormat.Png);
        Save(gradient, "page.jpg", SKEncodedImageFormat.Jpeg);
        Save(gradient, "book/100% صفحه ?.png", SKEncodedImageFormat.Png);
        Save(gradient, "../secret.png", SKEncodedImageFormat.Png);
        Save(gradient, ".hidden.png", SKEncodedImageFormat.Png);
        await File.WriteAllTextAsync(Path.Join(_folder, "notes.txt"), "secret");
        await File.WriteAllTextAsync(Path.Join(_folder, "text.png"), "no image");
        var png = await File.ReadAllBytesAsync(Path.Join(_folder, "page.png"));
        await File.WriteAllBytesAsync(Path.Join(_folder, "damaged.png"), png[..(png.Length / 2)]);
        _client.BaseAddress = new Uri(await StartAsync(_ => { }));
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        foreach (var application in _applications) await application.DisposeAsync();
        Directory.Delete(_outside, true);
    }

    [Fact]
    public async Task Info_Version3_DescribesTheImage()
    {
        using var response = await _client.GetAsync("iiif/3/page.png/info.json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/ld+json; profile=\"http://iiif.io/api/image/3/context.json\"");
        response.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
        var json = JObject.Parse(await response.Content.ReadAsStringAsync());
        json.Properties().First().Name.Should().Be("@context");
        JToken.DeepEquals(json, JObject.Parse($$"""
            {
              "@context": "http://iiif.io/api/image/3/context.json", "id": "{{_client.BaseAddress}}iiif/3/page.png", "type": "ImageService3",
              "protocol": "http://iiif.io/api/image", "profile": "level2", "maxWidth": 250,
              "extraFormats": ["webp"], "extraQualities": ["color", "gray", "bitonal"], "extraFeatures": ["mirroring", "sizeUpscaling"],
              "width": 301, "height": 203, "sizes": [{ "width": 76, "height": 51 }, { "width": 151, "height": 102 }],
              "tiles": [{ "width": 100, "scaleFactors": [1, 2, 4] }]
            }
            """)).Should().BeTrue(json.ToString());
    }

    [Fact]
    public async Task Info_Version2_IsReadByTheSdk()
    {
        using var response = await _client.GetAsync("iiif/2/page.png/info.json");

        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        var service = Service.FromInfoJson(await response.Content.ReadAsStringAsync());
        service.Id.Should().Be($"{_client.BaseAddress}iiif/2/page.png");
        service.MaxWidth.Should().Be(250);
        var source = ViewerImageSource.FromService(service);
        source.Version.Should().Be(Serializer.Viewer.ImageApiVersion.V2);
        source.ComplianceLevel.Should().Be(ImageApiComplianceLevel.Level2);
    }

    [Theory]
    [InlineData("3", "application/json", "application/json")]
    [InlineData("3", "text/html,*/*;q=0.8", "application/json")]
    [InlineData("2", "application/ld+json", "application/ld+json")]
    public async Task Info_ContentType_FollowsTheRequest(string version, string accept, string expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"iiif/{version}/page.png/info.json");
        request.Headers.Accept.ParseAdd(accept);
        using var response = await _client.SendAsync(request);

        response.Content.Headers.ContentType!.ToString().Should().Be(expected);
    }

    [Fact]
    public async Task Identifier_WithSpecialCharacters_IsTheSameEverywhere()
    {
        var address = $"{_client.BaseAddress}iiif/3/{Uri.EscapeDataString("book/100% صفحه ?.png")}";

        using var redirect = await _client.GetAsync(address);
        redirect.StatusCode.Should().Be(HttpStatusCode.SeeOther);
        redirect.Headers.Location!.OriginalString.Should().Be($"{address}/info.json");
        JObject.Parse(await _client.GetStringAsync($"{address}/info.json"))["id"]!.Value<string>().Should().Be(address);
        (await GetImage($"{address}/full/max/0/default.png")).Width.Should().Be(250);
    }

    [Theory]
    [InlineData("missing.png")]
    [InlineData("notes.txt")]
    [InlineData("book")]
    [InlineData(".hidden.png")]
    [InlineData("..%2Fsecret.png")]
    [InlineData("book%2F..%2F..%2Fsecret.png")]
    [InlineData("book%2F..%2Fpage.png")]
    [InlineData("%2Fpage.png")]
    [InlineData("book%2F%2Fpage.png")]
    [InlineData("..%5Csecret.png")]
    [InlineData("..%252Fsecret.png")]
    [InlineData("page.png%3Astream.png")]
    [InlineData("page.png%0A.png")]
    public async Task Identifier_OutsideOfTheImages_IsNotFound(string identifier)
    {
        (await SendRawAsync($"/iiif/3/{identifier}/info.json")).Should().StartWith("HTTP/1.1 404");
        (await SendRawAsync($"/iiif/3/{identifier}/full/max/0/default.jpg")).Should().StartWith("HTTP/1.1 404");
    }

    [Fact]
    public async Task Identifier_AbsolutePath_IsNotFound()
    {
        var path = Uri.EscapeDataString(Path.Join(_outside, "secret.png"));

        (await SendRawAsync($"/iiif/3/{path}/info.json")).Should().StartWith("HTTP/1.1 404");
    }

    [Theory]
    [InlineData("page.png")]
    [InlineData("page.jpg")]
    public async Task Tiles_OfTheViewer_MatchTheImageOnEveryLevel(string file)
    {
        foreach (var version in new[] { 2, 3 })
        {
            var provider = new HttpImageInfoProvider(_client);
            var source = ViewerImageSource.FromInfoJson(await provider.GetInfoJsonAsync($"{_client.BaseAddress}iiif/{version}/{file}/info.json"), new TileSourceOptions { Format = Serializer.Properties.ImageFormat.Png });
            source.Levels.Should().HaveCount(3);

            foreach (var level in source.Levels)
            foreach (var tile in source.GetTiles(level, new PixelRegion(0, 0, Width, Height)))
            {
                using var image = await GetImage(tile.Url);
                new PixelSize(image.Width, image.Height).Should().Be(tile.Size);
                // The gradient tells where a pixel comes from: the middle of the pixels that it stands for.
                foreach (var (x, y) in new[] { (0, 0), (image.Width / 2, image.Height / 2), (image.Width - 2, image.Height - 2) }.Where(p => p.Item1 >= 0 && p.Item2 >= 0))
                    ShouldBeClose(image.GetPixel(x, y), ColorAt(tile.Region.X + (x + 0.5) * level.ScaleFactor - 0.5, tile.Region.Y + (y + 0.5) * level.ScaleFactor - 0.5), $"{tile.Url} at {x},{y}");
            }
        }
    }

    [Fact]
    public async Task Viewer_ShowsTheImage()
    {
        var info = await _client.GetStringAsync("iiif/3/page.png/info.json");
        using var renderer = new Serializer.Viewer.Skia.ImageRenderer(new HttpImageDataProvider(_client));
        renderer.SetImages([new PlacedImage(ViewerImageSource.FromInfoJson(info))]);
        using var bitmap = new SKBitmap(Width, Height);
        using var canvas = new SKCanvas(bitmap);
        var viewport = new Viewport(0, 0, 1, Width, Height);

        renderer.Render(canvas, viewport);
        for (var i = 0; i < 1000 && renderer.IsLoading; i++) await Task.Delay(10);
        renderer.Render(canvas, viewport);

        foreach (var (x, y) in new[] { (5, 5), (99, 99), (100, 100), (200, 150), (299, 201) }) ShouldBeClose(bitmap.GetPixel(x, y), ColorAt(x, y), $"{x},{y}");
    }

    [Theory]
    [InlineData("0", 0, 0, 100, 50)]
    [InlineData("90", 0, 49, 50, 100)]
    [InlineData("180", 99, 49, 100, 50)]
    [InlineData("270", 99, 0, 50, 100)]
    [InlineData("!0", 99, 0, 100, 50)]
    [InlineData("!90", 99, 49, 50, 100)]
    public async Task Rotation_TurnsClockwiseAfterMirroring(string rotation, int x, int y, int width, int height)
    {
        using var image = await GetImage($"iiif/3/page.png/100,100,100,50/max/{rotation}/default.png");

        (image.Width, image.Height).Should().Be((width, height));
        // x and y are the pixel of the region that has to be at the top left afterwards.
        ShouldBeClose(image.GetPixel(0, 0), ColorAt(100 + x, 100 + y), rotation);
    }

    [Fact]
    public async Task Quality_RemovesColors()
    {
        using var gray = await GetImage("iiif/3/page.png/full/max/0/gray.png");
        using var bitonal = await GetImage("iiif/3/page.png/full/max/0/bitonal.png");

        gray.Pixels.Should().OnlyContain(x => x.Red == x.Green && x.Green == x.Blue);
        gray.Pixels.Distinct().Count().Should().BeGreaterThan(50);
        bitonal.Pixels.Distinct().Should().BeEquivalentTo([SKColors.Black, SKColors.White]);
    }

    [Theory]
    [InlineData("jpg", "image/jpeg")]
    [InlineData("webp", "image/webp")]
    public async Task Transparency_IsWhiteOnlyWhereTheFormatHasNone(string format, string mediaType)
    {
        using var transparent = new SKBitmap(20, 20);
        transparent.Erase(SKColors.Transparent);
        Save(transparent, "transparent.png", SKEncodedImageFormat.Png);

        using var response = await _client.GetAsync($"iiif/3/transparent.png/full/max/0/default.{format}");
        using var image = SKBitmap.Decode(await response.Content.ReadAsByteArrayAsync());

        response.Content.Headers.ContentType!.ToString().Should().Be(mediaType);
        image.GetPixel(5, 5).Should().Be(format == "jpg" ? SKColors.White : SKColors.Empty);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public async Task Photo_IsTurnedAsItsExifSays(byte orientation)
    {
        // The corners of the turned image, seen from the pixels in the file: top left, top right, bottom left.
        var corners = orientation switch
        {
            1 => "0,0 1,0 0,1",
            2 => "1,0 0,0 1,1",
            3 => "1,1 0,1 1,0",
            4 => "0,1 1,1 0,0",
            5 => "0,0 0,1 1,0",
            6 => "0,1 0,0 1,1",
            7 => "1,1 1,0 0,1",
            _ => "1,0 1,1 0,0"
        };
        var jpeg = await File.ReadAllBytesAsync(Path.Join(_folder, "page.jpg"));
        byte[] exif = [0xFF, 0xE1, 0, 34, .. "Exif\0\0MM\0*"u8, 0, 0, 0, 8, 0, 1, 1, 0x12, 0, 3, 0, 0, 0, 1, 0, orientation, 0, 0, 0, 0, 0, 0];
        await File.WriteAllBytesAsync(Path.Join(_folder, "photo.jpg"), [.. jpeg[..2], .. exif, .. jpeg[2..]]);
        var (width, height) = orientation < 5 ? (Width, Height) : (Height, Width);

        var info = JObject.Parse(await _client.GetStringAsync("iiif/3/photo.jpg/info.json"));
        using var left = await GetImage("iiif/3/photo.jpg/0,0,20,20/max/0/default.png");
        using var right = await GetImage($"iiif/3/photo.jpg/{width - 20},0,20,20/max/0/default.png");

        (info["width"]!.Value<int>(), info["height"]!.Value<int>()).Should().Be((width, height));
        using var bottom = await GetImage($"iiif/3/photo.jpg/0,{height - 20},20,20/max/0/default.png");
        var expected = corners.Split(' ').Select(x => x.Split(',')).Select(x => ColorAt(x[0] == "0" ? 2 : Width - 3, x[1] == "0" ? 2 : Height - 3)).ToArray();
        ShouldBeClose(left.GetPixel(2, 2), expected[0], "top left", 12);
        ShouldBeClose(right.GetPixel(17, 2), expected[1], "top right", 12);
        ShouldBeClose(bottom.GetPixel(2, 17), expected[2], "bottom left", 12);
    }

    [Fact]
    public async Task Image_KnownToTheBrowser_IsNotSentAgainUntilTheFileChanges()
    {
        const string address = "iiif/3/page.png/full/100,/0/default.jpg";
        using var first = await _client.GetAsync(address);
        first.Headers.CacheControl!.ToString().Should().Be("max-age=3600, private");

        using var second = await GetAgain();
        second.StatusCode.Should().Be(HttpStatusCode.NotModified);

        using var other = new SKBitmap(200, 100);
        Save(other, "page.png", SKEncodedImageFormat.Png);
        using var third = await GetAgain();
        third.StatusCode.Should().Be(HttpStatusCode.OK);
        using var image = SKBitmap.Decode(await third.Content.ReadAsByteArrayAsync());
        image.Height.Should().Be(50);

        async Task<HttpResponseMessage> GetAgain()
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            request.Headers.IfNoneMatch.Add(first.Headers.ETag!);
            return await _client.SendAsync(request);
        }
    }

    [Fact]
    public async Task Image_RequestedAgain_ComesFromTheCache()
    {
        var first = await _client.GetByteArrayAsync("iiif/3/page.jpg/full/100,/0/default.jpg");
        var server = _applications[0].Services.GetRequiredService<IiifImageServer>();
        server.Decoded.RemoveUnused(TimeSpan.Zero);

        var second = await _client.GetByteArrayAsync("iiif/2/page.jpg/full/100,/0/color.jpg");

        second.Should().Equal(first);
        server.Decoded.UsedBytes.Should().Be(0, "nothing was decoded again");
    }

    [Theory]
    [InlineData("iiif/3/page.png/full/251,/0/default.jpg", 400)]
    [InlineData("iiif/3/page.png/full/max/0/default.tif", 400)]
    [InlineData("iiif/3/text.png/info.json", 500)]
    [InlineData("iiif/3/damaged.png/full/max/0/default.jpg", 500)]
    public async Task Error_IsExplainedAndNotCached(string address, int status)
    {
        using var response = await _client.GetAsync(address);

        ((int)response.StatusCode).Should().Be(status);
        response.Headers.CacheControl.Should().BeNull();
        response.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
        (await response.Content.ReadAsStringAsync()).Should().NotBeEmpty().And.NotContain(_folder);
    }

    [Fact]
    public async Task Image_LargerThanTheMemoryLimit_IsNotDecoded()
    {
        var root = await StartAsync(x => x.DecodedMemoryLimit = Width * Height * 4);

        using var response = await _client.GetAsync($"{root}iiif/3/page.png/info.json");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        _applications[1].Services.GetRequiredService<IiifImageServer>().GetSize("page.png").Should().BeNull();
    }

    [Fact]
    public async Task ManyRequests_StayWithinTheMemoryLimit_AndSomeAreRefusedWhenTooManyWait()
    {
        // One image fits at a time, so every level has to wait for the one before.
        var root = await StartAsync(x =>
        {
            x.DecodedMemoryLimit = Width * Height * 5 + 2000;
            x.TileMemoryLimit = 0;
            x.MaxConcurrentRequests = 2;
            x.MaxWaitingRequests = 20;
        });

        var answers = await Task.WhenAll(Enumerable.Range(0, 200).Select(async i =>
        {
            using var response = await _client.GetAsync($"{root}iiif/3/page.{(i % 2 == 0 ? "png" : "jpg")}/full/{20 + i},/0/default.jpg");
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable) response.Headers.RetryAfter.Should().NotBeNull();
            return response.StatusCode;
        }));

        answers.Should().OnlyContain(x => x == HttpStatusCode.OK || x == HttpStatusCode.ServiceUnavailable);
        answers.Should().Contain(HttpStatusCode.OK);
        _applications[1].Services.GetRequiredService<IiifImageServer>().Decoded.UsedBytes.Should().BeLessThanOrEqualTo(Width * Height * 5 + 2000);
    }

    [Fact]
    public async Task Head_And_Options_AreAnswered()
    {
        using var headRequest = new HttpRequestMessage(HttpMethod.Head, "iiif/3/page.png/full/max/0/default.jpg");
        using var optionsRequest = new HttpRequestMessage(HttpMethod.Options, "iiif/3/page.png/info.json");
        using var head = await _client.SendAsync(headRequest);
        using var options = await _client.SendAsync(optionsRequest);

        head.StatusCode.Should().Be(HttpStatusCode.OK);
        head.Content.Headers.ContentLength.Should().BePositive();
        options.StatusCode.Should().Be(HttpStatusCode.NoContent);
        options.Headers.GetValues("Access-Control-Allow-Methods").Single().Should().Contain("GET");
    }

    [Fact]
    public async Task GetSize_IsForManifests()
    {
        var server = _applications[0].Services.GetRequiredService<IiifImageServer>();

        server.GetSize("book/100% صفحه ?.png").Should().Be(new ImageSize(Width, Height));
        server.GetSize("../secret.png").Should().BeNull();
        await FluentActions.Awaiting(() => StartAsync(x => x.TileSize = 251)).Should().ThrowAsync<InvalidOperationException>("tiles can't be larger than allowed");
    }

    private static SKColor ColorAt(double x, double y)
    {
        return new SKColor((byte)Math.Round(x * 255 / Width), (byte)Math.Round(y * 255 / Height), 100);
    }

    private static void ShouldBeClose(SKColor actual, SKColor expected, string because, int tolerance = 5)
    {
        Math.Max(Math.Abs(actual.Red - expected.Red), Math.Max(Math.Abs(actual.Green - expected.Green), Math.Abs(actual.Blue - expected.Blue)))
            .Should().BeLessThanOrEqualTo(tolerance, "{0} should be {1} and not {2}", because, expected, actual);
    }

    private static SKBitmap CreateGradient()
    {
        var bitmap = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++) bitmap.SetPixel(x, y, ColorAt(x, y));
        }

        return bitmap;
    }

    private void Save(SKBitmap bitmap, string name, SKEncodedImageFormat format)
    {
        using var data = bitmap.Encode(format, 100);
        File.WriteAllBytes(Path.Join(_folder, name), data.ToArray());
    }

    private async Task<SKBitmap> GetImage(string address)
    {
        return SKBitmap.Decode(await _client.GetByteArrayAsync(address));
    }

    /// <summary>HttpClient would already resolve ".." itself.</summary>
    private async Task<string> SendRawAsync(string path)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(_client.BaseAddress!.Host, _client.BaseAddress.Port);
        await using var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"GET {path} HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n"));
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    private async Task<string> StartAsync(Action<ImageServerOptions> configure)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddIiifImageServer(options =>
        {
            options.Folder = _folder;
            options.TileSize = 100;
            options.MaxSideLength = 250;
            configure(options);
        });
        var application = builder.Build();
        _applications.Add(application);
        application.MapIiifImages();
        await application.StartAsync();
        return application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single() + "/";
    }
}
