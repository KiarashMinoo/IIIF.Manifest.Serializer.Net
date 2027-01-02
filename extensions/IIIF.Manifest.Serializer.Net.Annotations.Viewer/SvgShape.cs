using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using IIIF.Manifests.Serializer.Nodes;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     Reads the outline from the SVG of a selector. Annotation tools write a few basic shapes, so this isn't a full SVG reader.
/// </summary>
internal static class SvgShape
{
    /// <summary>The size that the coordinates on a canvas refer to. Canvases without one count as 1 by 1, as in the viewers.</summary>
    public static SKSize GetSize(Canvas canvas)
    {
        return new SKSize(canvas.Width is > 0 and var width ? width : 1, canvas.Height is > 0 and var height ? height : 1);
    }

    /// <summary>
    ///     Returns null if there is no shape, if the SVG isn't valid, or if it uses <c>transform</c>, which isn't supported. No
    ///     mark is better than one in the wrong place.
    /// </summary>
    public static SKPath? Parse(string svg, Canvas canvas)
    {
        XElement root;
        try
        {
            // The markup comes from whoever wrote the annotation. Without DTDs, it can't refer to files or expand endlessly.
            using var reader = XmlReader.Create(new StringReader(svg), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            root = XElement.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }

        if (root.DescendantsAndSelf().Any(x => x.Attribute("transform") is not null)) return null;

        // The viewBox stands for the whole canvas.
        var toCanvas = SKMatrix.Identity;
        if (ReadNumbers((string?)root.Attribute("viewBox")) is [var left, var top, > 0 and var width, > 0 and var height])
        {
            var size = GetSize(canvas);
            toCanvas = SKMatrix.CreateTranslation(-left, -top).PostConcat(SKMatrix.CreateScale(size.Width / width, size.Height / height));
        }

        using var builder = new SKPathBuilder();
        foreach (var shape in root.DescendantsAndSelf().Select(ReadShape).OfType<SKPath>())
        {
            using (shape)
            {
                shape.Transform(toCanvas);
                builder.AddPath(shape);
            }
        }

        var result = builder.Detach();
        if (!result.IsEmpty) return result;

        result.Dispose();
        return null;
    }

    private static SKPath? ReadShape(XElement element)
    {
        using var path = new SKPathBuilder();
        switch (element.Name.LocalName)
        {
            case "path":
                return SKPath.ParseSvgPathData((string?)element.Attribute("d") ?? string.Empty);
            case "rect":
                path.AddRect(SKRect.Create(Read("x"), Read("y"), Read("width"), Read("height")));
                break;
            case "circle":
                path.AddCircle(Read("cx"), Read("cy"), Read("r"));
                break;
            case "ellipse":
                path.AddOval(new SKRect(Read("cx") - Read("rx"), Read("cy") - Read("ry"), Read("cx") + Read("rx"), Read("cy") + Read("ry")));
                break;
            case "line":
                path.MoveTo(Read("x1"), Read("y1"));
                path.LineTo(Read("x2"), Read("y2"));
                break;
            case "polygon" or "polyline" when ReadNumbers((string?)element.Attribute("points")) is { Count: >= 4 } numbers:
                var points = Enumerable.Range(0, numbers.Count / 2).Select(i => new SKPoint(numbers[2 * i], numbers[2 * i + 1])).ToArray();
                path.AddPoly(points, element.Name.LocalName == "polygon");
                break;
        }

        return path.Detach();

        float Read(string name)
        {
            return ReadNumbers((string?)element.Attribute(name)) is [var number, ..] ? number : 0;
        }
    }

    private static List<float> ReadNumbers(string? text)
    {
        var numbers = new List<float>();
        foreach (var part in (text ?? string.Empty).Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var number = part.EndsWith("px", StringComparison.Ordinal) ? part[..^2] : part;
            if (!float.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return [];
            numbers.Add(value);
        }

        return numbers;
    }
}
