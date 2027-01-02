using System.Globalization;

namespace IIIF.Manifests.Serializer.ImageServer;

internal enum ImageQuality
{
    Color,
    Gray,
    Bitonal
}

internal enum ImageFormat
{
    Jpg,
    Png,
    Webp
}

/// <summary>
///     What a request asks for, in pixels of the full image. Different ways to ask for the same give equal values.
/// </summary>
/// <param name="X">Left edge of the region.</param>
/// <param name="Y">Top edge of the region.</param>
/// <param name="Region">Size of the region, which is completely inside of the image.</param>
/// <param name="Size">Size of the result before it is rotated.</param>
/// <param name="Mirrored">Whether left and right are swapped, before rotating.</param>
/// <param name="Rotation">0, 90, 180, or 270 degrees clockwise.</param>
/// <param name="Quality">Colors of the result.</param>
/// <param name="Format">File format of the result.</param>
internal readonly record struct ImageRequest(int X, int Y, ImageSize Region, ImageSize Size, bool Mirrored, int Rotation, ImageQuality Quality, ImageFormat Format)
{
    public static ImageRequest Parse(ImageApiVersion version, ImageSize image, int maxSideLength, string region, string size, string rotation, string file)
    {
        var (x, y, regionSize) = ParseRegion(region, image);
        var mirrored = rotation.StartsWith('!');
        var degrees = (mirrored ? rotation[1..] : rotation) switch
        {
            "0" or "360" => 0,
            "90" => 90,
            "180" => 180,
            "270" => 270,
            _ => throw ImageApiException.BadRequest("The rotation has to be 0, 90, 180, or 270, with an optional '!' before it.")
        };
        var (quality, format) = ParseFile(file);
        return new ImageRequest(x, y, regionSize, ParseSize(version, size, regionSize, maxSideLength), mirrored, degrees, quality, format);
    }

    private static (int X, int Y, ImageSize Size) ParseRegion(string text, ImageSize image)
    {
        if (text == "full") return (0, 0, image);
        if (text == "square")
        {
            var side = Math.Min(image.Width, image.Height);
            return ((image.Width - side) / 2, (image.Height - side) / 2, new ImageSize(side, side));
        }

        long left, top, right, bottom;
        if (text.StartsWith("pct:", StringComparison.Ordinal))
        {
            var parts = text[4..].Split(',');
            if (parts.Length != 4) throw Invalid();
            var values = parts.Select(x => ParseNumber(x) ?? throw Invalid()).ToArray();
            left = ToPixels(values[0], image.Width);
            top = ToPixels(values[1], image.Height);
            right = ToPixels(values[0] + values[2], image.Width);
            bottom = ToPixels(values[1] + values[3], image.Height);
        }
        else
        {
            var parts = text.Split(',');
            if (parts.Length != 4) throw Invalid();
            var values = parts.Select(x => ParseInteger(x) ?? throw Invalid()).ToArray();
            left = values[0];
            top = values[1];
            right = (long)values[0] + values[2];
            bottom = (long)values[1] + values[3];
        }

        right = Math.Min(right, image.Width);
        bottom = Math.Min(bottom, image.Height);
        if (left >= right || top >= bottom) throw ImageApiException.BadRequest("The region is empty or outside of the image.");

        return ((int)left, (int)top, new ImageSize((int)(right - left), (int)(bottom - top)));

        static long ToPixels(double percent, int length) => (long)Math.Round(Math.Min(percent, 100) / 100 * length);

        static ImageApiException Invalid() => ImageApiException.BadRequest("The region has to be 'full', 'square', 'x,y,w,h', or 'pct:x,y,w,h'.");
    }

    private static ImageSize ParseSize(ImageApiVersion version, string text, ImageSize region, int maxSideLength)
    {
        // 2.1 has no syntax for enlarging, and leaves it to the server whether it does so.
        var upscale = version == ImageApiVersion.V3 && text.StartsWith('^');
        if (upscale) text = text[1..];

        if (text == "max") return Fit(region, maxSideLength, maxSideLength, upscale);

        ImageSize size;
        if (text == "full" && version == ImageApiVersion.V2)
        {
            size = region;
        }
        else if (text.StartsWith("pct:", StringComparison.Ordinal))
        {
            var factor = (ParseNumber(text[4..]) ?? throw Invalid()) / 100;
            size = new ImageSize(ToLength(region.Width * factor), ToLength(region.Height * factor));
        }
        else
        {
            var confined = text.StartsWith('!');
            var parts = (confined ? text[1..] : text).Split(',');
            if (parts.Length != 2 || (parts[0].Length == 0 && parts[1].Length == 0)) throw Invalid();
            int? width = parts[0].Length == 0 ? null : ParseInteger(parts[0]) ?? throw Invalid();
            int? height = parts[1].Length == 0 ? null : ParseInteger(parts[1]) ?? throw Invalid();
            if (width == 0 || height == 0) throw Empty();

            if (confined)
            {
                if (width is null || height is null) throw Invalid();
                return Fit(region, Math.Min(width.Value, maxSideLength), Math.Min(height.Value, maxSideLength), upscale);
            }

            size = new ImageSize(
                width ?? GetOtherSide(region.Height, height!.Value, region.Width),
                height ?? GetOtherSide(region.Width, width!.Value, region.Height));
        }

        if (size.Width == 0 || size.Height == 0) throw Empty();
        if (!upscale && (size.Width > region.Width || size.Height > region.Height))
            throw ImageApiException.BadRequest("The size is larger than the region." + (version == ImageApiVersion.V3 ? " To enlarge it, put '^' before the size." : ""));
        if (size.Width > maxSideLength || size.Height > maxSideLength)
            throw ImageApiException.BadRequest($"The size is larger than the {maxSideLength} pixels that this server allows for each side.");

        return size;

        static ImageApiException Empty() => ImageApiException.BadRequest("The size is less than one pixel.");

        static ImageApiException Invalid() => ImageApiException.BadRequest("The size isn't valid.");
    }

    /// <summary>
    ///     The length of the side that isn't given, which is never rounded to nothing. Viewers round up both sides of a tile,
    ///     so at the edge of the image, keeping the exact proportions would make it a pixel longer than they expect.
    /// </summary>
    private static int GetOtherSide(int from, int to, int other)
    {
        for (var factor = 1; factor <= from && factor < int.MaxValue / 2; factor *= 2)
        {
            if ((from - 1) / factor + 1 == to) return (other - 1) / factor + 1;
        }

        return Math.Max(1, ToLength((double)other * to / from));
    }

    private static ImageSize Fit(ImageSize region, int maxWidth, int maxHeight, bool upscale)
    {
        var scale = Math.Min((double)maxWidth / region.Width, (double)maxHeight / region.Height);
        if (!upscale) scale = Math.Min(1, scale);
        return new ImageSize(Math.Max(1, ToLength(region.Width * scale)), Math.Max(1, ToLength(region.Height * scale)));
    }

    private static (ImageQuality, ImageFormat) ParseFile(string text)
    {
        var dot = text.IndexOf('.');
        var quality = (dot < 0 ? text : text[..dot]) switch
        {
            "default" or "color" => ImageQuality.Color,
            "gray" => ImageQuality.Gray,
            "bitonal" => ImageQuality.Bitonal,
            _ => throw ImageApiException.BadRequest("The quality has to be default, color, gray, or bitonal.")
        };
        var format = (dot < 0 ? "" : text[(dot + 1)..]) switch
        {
            "jpg" => ImageFormat.Jpg,
            "png" => ImageFormat.Png,
            "webp" => ImageFormat.Webp,
            _ => throw ImageApiException.BadRequest("The format has to be jpg, png, or webp.")
        };
        return (quality, format);
    }

    private static int ToLength(double value)
    {
        return (int)Math.Min(int.MaxValue, Math.Round(value, MidpointRounding.AwayFromZero));
    }

    private static int? ParseInteger(string text)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static double? ParseNumber(string text)
    {
        // double.TryParse alone would also take "NaN" and "Infinity".
        return text.All(x => char.IsAsciiDigit(x) || x == '.') && double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }
}
