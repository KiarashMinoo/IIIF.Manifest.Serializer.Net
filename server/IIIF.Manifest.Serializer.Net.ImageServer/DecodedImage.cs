using System.Runtime.InteropServices;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.ImageServer;

/// <summary>An image in memory, in full resolution or reduced by a power of two. Can be drawn by several threads at once.</summary>
internal sealed class DecodedImage : IDisposable
{
    private readonly SKBitmap _bitmap;

    private DecodedImage(SKBitmap bitmap, int factor)
    {
        // Otherwise the image would be a copy.
        bitmap.SetImmutable();
        _bitmap = bitmap;
        Factor = factor;
        Image = SKImage.FromBitmap(bitmap);
    }

    public SKImage Image { get; }

    /// <summary>How many pixels of the file one pixel stands for, in each direction.</summary>
    public int Factor { get; }

    public long Bytes => _bitmap.ByteCount;

    public void Dispose()
    {
        Image.Dispose();
        _bitmap.Dispose();
    }

    /// <summary>The most memory that <see cref="Decode" /> needs: the image as it is read, and while it is reduced, also the next step.</summary>
    public static long GetPeakBytes(ImageSize encodedSize, SKEncodedImageFormat format, int factor)
    {
        var size = encodedSize.ReducedBy(GetReadingFactor(format, factor));
        return size.DecodedBytes + size.ReducedBy(2).DecodedBytes;
    }

    /// <summary>Reads an image, reduced by a power of two.</summary>
    /// <exception cref="InvalidDataException">The file is damaged, or has changed.</exception>
    public static DecodedImage Decode(Stream stream, ImageSize expectedSize, int factor)
    {
        using var codec = SKCodec.Create(stream);
        if (codec is null || new ImageSize(codec.Info.Width, codec.Info.Height) != expectedSize) throw new InvalidDataException("The file has changed while it was read.");

        var readingFactor = GetReadingFactor(codec.EncodedFormat, factor);
        var size = expectedSize.ReducedBy(readingFactor);
        var alphaType = codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul;
        var bitmap = Allocate(size, alphaType);
        try
        {
            var result = codec.GetPixels(bitmap.Info, bitmap.GetPixels());
            if (result != SKCodecResult.Success) throw new InvalidDataException($"The image can't be decoded: {result}.");

            for (var current = readingFactor; current < factor; current *= 2)
            {
                var half = Halve(bitmap);
                bitmap.Dispose();
                bitmap = half;
            }

            return new DecodedImage(bitmap, factor);
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    /// <summary>JPEG can be read in a reduced size, up to an eighth, which is many times faster and needs less memory.</summary>
    private static int GetReadingFactor(SKEncodedImageFormat format, int factor)
    {
        return format == SKEncodedImageFormat.Jpeg ? Math.Min(factor, 8) : 1;
    }

    private static SKBitmap Allocate(ImageSize size, SKAlphaType alphaType)
    {
        using var colorSpace = SKColorSpace.CreateSrgb();
        var bitmap = new SKBitmap();
        if (bitmap.TryAllocPixels(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, alphaType, colorSpace))) return bitmap;

        bitmap.Dispose();
        throw new InsufficientMemoryException($"There is no memory for an image of {size.Width} x {size.Height} pixels.");
    }

    /// <summary>
    ///     Every pixel becomes the average of 2 x 2. Scaling with SkiaSharp would stretch an odd length, and the pixels wouldn't
    ///     match the tiles anymore.
    /// </summary>
    internal static SKBitmap Halve(SKBitmap source)
    {
        // Reading a property of a bitmap is a call into native code, and too slow for the loops.
        var size = new ImageSize(source.Width, source.Height);
        var half = size.ReducedBy(2);
        var result = Allocate(half, source.AlphaType);
        var from = MemoryMarshal.Cast<byte, uint>(source.GetPixelSpan());
        var to = MemoryMarshal.Cast<byte, uint>(result.GetPixelSpan());
        for (var y = 0; y < half.Height; y++)
        {
            var upper = from.Slice(2 * y * size.Width, size.Width);
            var lower = from.Slice(Math.Min(2 * y + 1, size.Height - 1) * size.Width, size.Width);
            var row = to.Slice(y * half.Width, half.Width);
            for (var x = 0; x < size.Width / 2; x++) row[x] = Average(upper[2 * x], upper[2 * x + 1], lower[2 * x], lower[2 * x + 1]);
            if (size.Width % 2 != 0) row[^1] = Average(upper[^1], upper[^1], lower[^1], lower[^1]);
        }

        return result;
    }

    /// <summary>Averages all four channels at once, in two pairs that have enough room between them for the sums.</summary>
    private static uint Average(uint a, uint b, uint c, uint d)
    {
        const uint pair = 0x00FF00FF;
        const uint half = 0x00020002;
        var even = ((a & pair) + (b & pair) + (c & pair) + (d & pair) + half) >> 2;
        var odd = ((a >> 8 & pair) + (b >> 8 & pair) + (c >> 8 & pair) + (d >> 8 & pair) + half) >> 2;
        return (even & pair) | (odd & pair) << 8;
    }
}
