using SkiaSharp;

namespace IIIF.Manifests.Serializer.ImageServer;

/// <summary>Produces the requested image from a decoded one.</summary>
internal static class ImageRenderer
{
    /// <summary>The strongest reduction that still has enough pixels for the request.</summary>
    public static int SelectFactor(ImageRequest request)
    {
        // A partial pixel at the edge counts as one, so without the limit, a region of one pixel would allow any reduction.
        var limit = Math.Max(request.Region.Width, request.Region.Height) / 2;
        var factor = 1;
        while (factor <= limit && HasEnoughPixels(request.Region.ReducedBy(factor * 2), request.Size)) factor *= 2;
        return factor;
    }

    public static byte[] Render(DecodedImage source, ImageSize encodedSize, SKEncodedOrigin origin, ImageRequest request, int quality)
    {
        var (width, height) = (request.Size.Width, request.Size.Height);
        var turned = request.Rotation % 180 != 0;
        var opaque = request.Format == ImageFormat.Jpg || source.Image.AlphaType == SKAlphaType.Opaque;
        using var colorSpace = SKColorSpace.CreateSrgb();
        var info = new SKImageInfo(turned ? height : width, turned ? width : height, SKColorType.Rgba8888, opaque ? SKAlphaType.Opaque : SKAlphaType.Premul, colorSpace);

        using var surface = SKSurface.Create(info) ?? throw new InsufficientMemoryException("There is no memory for the requested image.");
        surface.Canvas.Clear(opaque ? SKColors.White : SKColors.Transparent);

        // Written in the order in which the steps apply to the pixels of the decoded image.
        var matrix = SKMatrix.CreateScale(source.Factor, source.Factor)
            .PostConcat(GetOrientation(origin, encodedSize))
            .PostConcat(SKMatrix.CreateTranslation(-request.X, -request.Y))
            .PostConcat(SKMatrix.CreateScale(GetScale(request.Region.Width, width, source.Factor), GetScale(request.Region.Height, height, source.Factor)));
        if (request.Mirrored) matrix = matrix.PostConcat(new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1));
        matrix = matrix.PostConcat(GetRotation(request.Rotation, width, height));

        // The whole image is drawn and not only the region, so that the edges of tiles blend with their neighbors.
        surface.Canvas.SetMatrix(matrix);
        using var filter = CreateFilter(request.Quality);
        using var paint = new SKPaint();
        paint.ColorFilter = filter;
        var enlarges = width > request.Region.Width || height > request.Region.Height;
        surface.Canvas.DrawImage(source.Image, 0, 0, enlarges ? new SKSamplingOptions(SKCubicResampler.Mitchell) : new SKSamplingOptions(SKFilterMode.Linear), paint);

        using var image = surface.Snapshot();
        using var data = image.Encode(ToSkia(request.Format), quality) ?? throw new InvalidOperationException("The image can't be encoded.");
        return data.ToArray();
    }

    private static bool HasEnoughPixels(ImageSize available, ImageSize needed)
    {
        return available.Width >= needed.Width && available.Height >= needed.Height;
    }

    /// <summary>
    ///     A tile at the right or lower edge can end with a partial pixel. Its exact scale is used, so that the pixels are copied
    ///     and not blurred.
    /// </summary>
    private static float GetScale(int from, int to, int factor)
    {
        return (from - 1) / factor + 1 == to ? 1f / factor : (float)to / from;
    }

    /// <summary>Cameras often save a photo turned, and note in the file how to hold it.</summary>
    private static SKMatrix GetOrientation(SKEncodedOrigin origin, ImageSize encoded)
    {
        var (w, h) = (encoded.Width, encoded.Height);
        return origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            _ => SKMatrix.Identity
        };
    }

    private static SKMatrix GetRotation(int degrees, int width, int height)
    {
        return degrees switch
        {
            90 => new SKMatrix(0, -1, height, 1, 0, 0, 0, 0, 1),
            180 => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
            270 => new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1),
            _ => SKMatrix.Identity
        };
    }

    private static SKColorFilter? CreateFilter(ImageQuality quality)
    {
        if (quality == ImageQuality.Color) return null;

        const float r = 0.2126f, g = 0.7152f, b = 0.0722f;
        var gray = SKColorFilter.CreateColorMatrix([r, g, b, 0, 0, r, g, b, 0, 0, r, g, b, 0, 0, 0, 0, 0, 1, 0]);
        if (quality == ImageQuality.Gray) return gray;

        using (gray)
        {
            var unchanged = Enumerable.Range(0, 256).Select(x => (byte)x).ToArray();
            var threshold = Enumerable.Range(0, 256).Select(x => x < 128 ? (byte)0 : (byte)255).ToArray();
            using var table = SKColorFilter.CreateTable(unchanged, threshold, threshold, threshold);
            return SKColorFilter.CreateCompose(table, gray);
        }
    }

    private static SKEncodedImageFormat ToSkia(ImageFormat format)
    {
        return format switch
        {
            ImageFormat.Png => SKEncodedImageFormat.Png,
            ImageFormat.Webp => SKEncodedImageFormat.Webp,
            _ => SKEncodedImageFormat.Jpeg
        };
    }
}
