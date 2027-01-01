using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Viewer.Wpf.Tests;

/// <summary>Serves plain images in one color each, and info.json documents, without a network.</summary>
internal sealed class FakeImages : IImageDataProvider, IImageInfoProvider
{
    public static readonly SKColor[] Colors = [SKColors.Red, SKColors.Lime, SKColors.Blue, SKColors.Yellow];

    public ConcurrentQueue<string> InfoRequests { get; } = [];

    public ConcurrentDictionary<string, bool> Broken { get; } = [];

    public ViewerConnection CreateConnection()
    {
        return new ViewerConnection(new CanvasImageLoader(new TileSourceResolver(this)), this);
    }

    /// <summary>Creates a manifest with square pages; page n has the color n.</summary>
    public static Manifest CreateManifest(int pages, string? behavior = null)
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        if (behavior is not null) manifest.AddBehavior(new Behavior(behavior));
        for (var i = 0; i < pages; i++)
        {
            var image = new ImageResource($"https://example.org/{i}.jpg", ImageFormat.Jpg)
                .AddService(new Service("http://iiif.io/api/image/3/context.json", $"https://example.org/{i}", "level2"));
            manifest.AddItem(new Canvas($"https://example.org/canvas/{i}", new Label($"{i}"), 1000, 1000)
                .AddAnnotation(new Annotation($"https://example.org/annotation/{i}", image, $"https://example.org/canvas/{i}")));
        }

        return manifest;
    }

    public Task<string> GetInfoJsonAsync(string url, CancellationToken cancellationToken = default)
    {
        InfoRequests.Enqueue(url);
        var id = url.Replace("/info.json", "");
        if (Broken.ContainsKey(id)) throw new HttpRequestException("broken");

        return Task.FromResult($$"""
                                 { "@context": "http://iiif.io/api/image/3/context.json", "id": "{{id}}", "type": "ImageService3", "protocol": "http://iiif.io/api/image",
                                   "profile": "level2", "width": 1000, "height": 1000, "tiles": [{ "width": 500, "scaleFactors": [1, 2, 4] }] }
                                 """);
    }

    public Task<byte[]> GetImageDataAsync(string url, CancellationToken cancellationToken = default)
    {
        var page = int.Parse(new Uri(url).Segments[1].TrimEnd('/'));
        return Task.FromResult(Encode(Colors[page % Colors.Length]));
    }

    public static byte[] Encode(SKColor color)
    {
        using var bitmap = new SKBitmap(50, 50);
        bitmap.Erase(color);
        return bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    public IEnumerable<int> GetRequestedPages()
    {
        return InfoRequests.Select(x => int.Parse(new Uri(x).Segments[1].TrimEnd('/')));
    }
}
