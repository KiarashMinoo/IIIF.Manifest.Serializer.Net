using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Tests.Editor;

public class NewImageTests
{
    private const string Info3 = """{"@context":"http://iiif.io/api/image/3/context.json","id":"https://example.org/iiif/a","type":"ImageService3","protocol":"http://iiif.io/api/image","profile":"level2","width":4000,"height":3000,"tiles":[{"width":512,"scaleFactors":[1,2]}]}""";
    private const string Info2 = """{"@context":"http://iiif.io/api/image/2/context.json","@id":"https://example.org/iiif/a","protocol":"http://iiif.io/api/image","profile":["http://iiif.io/api/image/2/level1.json",{"formats":["jpg"]}],"width":4000,"height":3000}""";

    private static Task<NewImage> Probe(string json, string url = "https://example.org/iiif/a")
    {
        return new ImageProbe(new InfoProvider(json)).ProbeAsync(url);
    }

    private static byte[] Encode(SKEncodedImageFormat format, int quality = 90)
    {
        using var bitmap = new SKBitmap(300, 200);
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(format, quality).ToArray();
    }

    // An Exif segment with nothing but the orientation, after the start marker.
    private static byte[] AddOrientation(byte[] jpeg, byte orientation)
    {
        byte[] segment =
        [
            0xFF, 0xE1, 0, 34, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0, (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8,
            0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, orientation, 0, 0, 0, 0, 0, 0
        ];
        return [.. jpeg[..2], .. segment, .. jpeg[2..]];
    }

    [Theory]
    [InlineData(Info3, "ImageService3", "max", "level2")]
    [InlineData(Info2, "ImageService2", "full", "http://iiif.io/api/image/2/level1.json")]
    public async Task ProbeAsync_Should_DescribeTheService(string info, string type, string size, string profile)
    {
        var image = await Probe(info);
        var manifest = new Manifest("https://example.org/book/manifest.json", new Label("Book"));
        var history = new EditHistory();
        var canvas = image.CreateCanvas(manifest, new Label("1"));
        history.Execute(EditCommands.Insert(manifest, canvas));

        canvas.Id.Should().StartWith("https://example.org/book/canvas/");
        (canvas.Width, canvas.Height).Should().Be((4000, 3000));
        foreach (var version in new[] { IiifPresentationVersion.V3_0, IiifPresentationVersion.V2_1 })
        {
            var opened = IiifSerializer.DeserializeManifest(IiifSerializer.Serialize(manifest, new IiifSerializerOptions(version)));
            var painted = ((Canvas)opened.Items.Single()).GetPaintedImages().Single();
            painted.Resource.Id.Should().Be($"https://example.org/iiif/a/full/{size}/0/default.jpg");
            (painted.Resource.Width, painted.Resource.Height).Should().Be((4000, 3000));
            (painted.Service!.Id, painted.Service.Type, painted.Service.Profile).Should().Be(("https://example.org/iiif/a", type, profile));
            painted.Bounds.Should().Be(new ContentRegion(0, 0, 4000, 3000));
        }

        history.Undo();
        manifest.Items.Should().BeEmpty();
        history.CanUndo.Should().BeFalse();
    }

    [Theory]
    [InlineData("https://example.org/iiif/a/")]
    [InlineData(" https://example.org/iiif/a/info.json?x=1 ")]
    public async Task ProbeAsync_Should_AcceptTheUrlOfTheServiceAndOfItsInfoJson(string url)
    {
        var provider = new InfoProvider(Info3);
        await new ImageProbe(provider).ProbeAsync(url);
        provider.Url.Should().Be("https://example.org/iiif/a/info.json");
    }

    [Fact]
    public async Task ProbeAsync_Should_TellWhatIsWrong()
    {
        await ((Func<Task>)(() => Probe(Info3, "file:///c:/a"))).Should().ThrowAsync<ArgumentException>();
        await ((Func<Task>)(() => Probe(Info3, "a"))).Should().ThrowAsync<ArgumentException>();
        foreach (var json in new[] { "<html>", "[]", "{}", """{"id":"https://example.org/a","width":1,"height":1}""", Info3.Replace("4000", "0"), "" })
            await ((Func<Task>)(() => Probe(json))).Should().ThrowAsync<InvalidDataException>(json);
        await ((Func<Task>)(() => Probe(Info2.Replace("/api/image/2/", "/api/image/1/")))).Should().ThrowAsync<NotSupportedException>();
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg, "image/jpeg")]
    [InlineData(SKEncodedImageFormat.Png, "image/png")]
    [InlineData(SKEncodedImageFormat.Webp, "image/webp")]
    [InlineData(SKEncodedImageFormat.Webp, "image/webp", 100)]
    public void FromFile_Should_ReadFormatAndSize(SKEncodedImageFormat format, string expected, int quality = 90)
    {
        using var file = new MemoryStream([1, 2, 3, .. Encode(format, quality)]) { Position = 3 };

        var image = NewImage.FromFile(file, "https://example.org/a");

        (image.Format.Value, image.Width, image.Height).Should().Be((expected, 300, 200));
        image.ServiceId.Should().BeNull();
        file.Position.Should().Be(3);
    }

    [Theory]
    [InlineData("47494638396102010300", "image/gif", 258, 3)]
    [InlineData("524946460000000057454250565038580A00000000000000020100030000", "image/webp", 259, 4)]
    [InlineData("49492A000800000002000001030001000000020100000101040001000000030000000000", "image/tiff", 258, 3)]
    [InlineData("4D4D002A0000000800030100000300000001010200000101000400000001000000030112000300000001000600000000", "image/tiff", 3, 258)]
    public void FromFile_Should_ReadOtherHeaders(string hex, string format, int width, int height)
    {
        using var file = new MemoryStream(Convert.FromHexString(hex));

        var image = NewImage.FromFile(file, "https://example.org/a");

        (image.Format.Value, image.Width, image.Height).Should().Be((format, width, height));
    }

    [Theory]
    [InlineData(1, 300, 200)]
    [InlineData(3, 300, 200)]
    [InlineData(6, 200, 300)]
    [InlineData(8, 200, 300)]
    public void FromFile_Should_TurnPhotosLikeBrowsersDo(byte orientation, int width, int height)
    {
        using var file = new UnseekableStream(AddOrientation(Encode(SKEncodedImageFormat.Jpeg), orientation));

        var image = NewImage.FromFile(file, "https://example.org/a.jpg");

        (image.Width, image.Height).Should().Be((width, height));
    }

    [Fact]
    public void FromFile_Should_RejectOtherAndIncompleteFiles()
    {
        foreach (var content in new[] { [], "hello world"u8.ToArray(), Encode(SKEncodedImageFormat.Jpeg)[..30], Encode(SKEncodedImageFormat.Png)[..20] })
            ((Action)(() => NewImage.FromFile(new MemoryStream(content), "https://example.org/a"))).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(100, 50, null)]
    [InlineData(1000, 502, null)]
    [InlineData(100, 100, "xywh=0,25,100,50")]
    [InlineData(200, 50, "xywh=50,0,100,50")]
    public void CreateAnnotation_Should_FitTheImageIntoTheCanvas(int canvasWidth, int canvasHeight, string? fragment)
    {
        var canvas = new Canvas("https://example.org/c", new Label("1"), canvasHeight, canvasWidth);
        var image = new NewImage("https://example.org/a.jpg", "image/jpeg", 2000, 1000);
        var history = new EditHistory();

        history.Execute(EditCommands.AddAnnotation(canvas, image.CreateAnnotation(canvas)));
        history.Execute(EditCommands.AddAnnotation(canvas, image.CreateAnnotation(canvas)));

        canvas.GetPaintedImages().Should().HaveCount(2);
        canvas.GetPaintedImages()[0].Annotation.Target.SourceId.Should().Be(fragment is null ? canvas.Id : $"{canvas.Id}#{fragment}");
    }

    private sealed class InfoProvider(string json) : IImageInfoProvider
    {
        public string? Url { get; private set; }

        public Task<string> GetInfoJsonAsync(string url, CancellationToken cancellationToken = default)
        {
            Url = url;
            return Task.FromResult(json);
        }
    }

    private sealed class UnseekableStream(byte[] content) : MemoryStream(content)
    {
        public override bool CanSeek => false;

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
    }
}
