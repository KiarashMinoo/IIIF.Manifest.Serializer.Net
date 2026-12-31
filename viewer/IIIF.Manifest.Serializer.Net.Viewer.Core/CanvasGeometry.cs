using System.Globalization;
using IIIF.Manifests.Serializer.Nodes;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Canvas sizes, and the <c>xywh</c> media fragments that select a part of a canvas.
/// </summary>
internal static class CanvasGeometry
{
    /// <summary>
    ///     Canvases without spatial dimensions, such as audio, count as 1 by 1, which is also what the core SDK
    ///     fills in when it reads a 3.0 document.
    /// </summary>
    public static PixelSize GetSize(Canvas canvas)
    {
        return new PixelSize(canvas.Width is > 0 and var width ? width : 1, canvas.Height is > 0 and var height ? height : 1);
    }

    /// <summary>Splits <c>{id}#{fragment}</c>. The fragment is empty when there is none.</summary>
    public static (string Id, string Fragment) SplitFragment(string uri)
    {
        var index = uri.IndexOf('#');
        return index < 0 ? (uri, string.Empty) : (uri[..index], uri[(index + 1)..]);
    }

    /// <summary>
    ///     Reads the <c>xywh</c> part of a media fragment, in canvas coordinates. Returns null when there is none,
    ///     or when it isn't valid: the Media Fragments specification says to ignore it then.
    /// </summary>
    public static ContentRegion? ParseRegion(string? fragment, Canvas canvas)
    {
        const string name = "xywh=";
        var value = fragment?.Split('&').FirstOrDefault(x => x.StartsWith(name, StringComparison.Ordinal))?[name.Length..];
        if (value is null) return null;

        var isPercent = value.StartsWith("percent:", StringComparison.Ordinal);
        var parts = value[(value.IndexOf(':') + 1)..].Split(',');
        var numbers = new double[4];
        if (parts.Length != numbers.Length) return null;

        for (var i = 0; i < parts.Length; i++)
            if (!double.TryParse(parts[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out numbers[i]))
                return null;

        var region = new ContentRegion(numbers[0], numbers[1], numbers[2], numbers[3]);
        if (region is not { Width: > 0, Height: > 0 }) return null;
        if (!isPercent) return region;

        var size = GetSize(canvas);
        return new ContentRegion(region.X * size.Width / 100, region.Y * size.Height / 100, region.Width * size.Width / 100, region.Height * size.Height / 100);
    }
}
