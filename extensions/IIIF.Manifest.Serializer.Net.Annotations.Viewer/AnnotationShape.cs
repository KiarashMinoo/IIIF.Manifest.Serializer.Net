using System.Globalization;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Shared.Selectors;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     Where one target of an annotation is, in canvas coordinates: a rectangle, a point, or any other outline.
/// </summary>
internal sealed class AnnotationShape
{
    private readonly SKPath? _path;

    private AnnotationShape(Annotation annotation, SKRect bounds, SKPath? path = null)
    {
        Annotation = annotation;
        Bounds = bounds;
        _path = path;
    }

    public Annotation Annotation { get; }

    /// <summary>The area around the shape. Without a size, it is a point.</summary>
    public SKRect Bounds { get; }

    private bool IsPoint => _path is null && Bounds is { Width: 0, Height: 0 };

    /// <summary>Finds everything on the canvas that has a place, in document order.</summary>
    public static IReadOnlyList<AnnotationShape> Find(Canvas canvas)
    {
        return (from page in canvas.Annotations
            from annotation in page.Items.OfType<Annotation>()
            from target in annotation.Targets
            let shape = Create(annotation, target, canvas)
            where shape is not null
            select shape).ToList();
    }

    public void Draw(SKCanvas surface, SKMatrix toScreen, float pointRadius, SKPaint fill, SKPaint edge, SKPaint line)
    {
        var rect = toScreen.MapRect(Bounds);
        if (IsPoint)
        {
            foreach (var paint in new[] { fill, edge, line }) surface.DrawCircle(rect.Left, rect.Top, pointRadius, paint);
        }
        else if (_path is null)
        {
            foreach (var paint in new[] { fill, edge, line }) surface.DrawRect(rect, paint);
        }
        else
        {
            // Transformed here and not on the surface, where the outline would be scaled too.
            using var path = new SKPath(_path);
            path.Transform(toScreen);
            foreach (var paint in new[] { fill, edge, line }) surface.DrawPath(path, paint);
        }
    }

    public bool Contains(SKPoint point, float tolerance)
    {
        if (IsPoint) return SKPoint.Distance(point, Bounds.Location) <= tolerance;

        var area = Bounds;
        area.Inflate(tolerance, tolerance);
        if (point.X < area.Left || point.X > area.Right || point.Y < area.Top || point.Y > area.Bottom) return false;
        if (_path is null || _path.Contains(point.X, point.Y)) return true;
        if (tolerance <= 0) return false;

        using var paint = new SKPaint { IsStroke = true, StrokeWidth = 2 * tolerance };
        using var outline = paint.GetFillPath(_path);
        return outline?.Contains(point.X, point.Y) == true;
    }

    private static AnnotationShape? Create(Annotation annotation, AnnotationTarget target, Canvas canvas)
    {
        var parts = target.SourceId.Split('#', 2);
        if (parts[0] != canvas.Id) return null;

        if (target.Selectors.Count == 0) return parts.Length == 2 ? CreateRegion(annotation, parts[1], canvas) : null;

        // Several selectors describe the same part. An outline is more exact than a rectangle.
        return target.Selectors.OrderBy(x => x is not SvgSelector).Select(x => Create(annotation, x, canvas)).FirstOrDefault(x => x is not null);
    }

    private static AnnotationShape? Create(Annotation annotation, ISelector selector, Canvas canvas)
    {
        return selector switch
        {
            SvgSelector svg => SvgShape.Parse(svg.Value, canvas) is { } path ? new AnnotationShape(annotation, path.Bounds, path) : null,
            PointSelector { X: { } x, Y: { } y } => new AnnotationShape(annotation, SKRect.Create(x, y, 0, 0)),
            FragmentSelector fragment => CreateRegion(annotation, fragment.Value, canvas),
            _ => null
        };
    }

    private static AnnotationShape? CreateRegion(Annotation annotation, string fragment, Canvas canvas)
    {
        return ParseRegion(fragment, canvas) is { } region ? new AnnotationShape(annotation, region) : null;
    }

    // The xywh part of a media fragment. As the specification says, one that isn't valid is ignored.
    private static SKRect? ParseRegion(string fragment, Canvas canvas)
    {
        const string name = "xywh=", percent = "percent:", pixel = "pixel:";
        var value = fragment.Split('&').FirstOrDefault(x => x.StartsWith(name, StringComparison.Ordinal))?[name.Length..];
        if (value is null) return null;

        var (scaleX, scaleY) = (1f, 1f);
        if (value.StartsWith(percent, StringComparison.Ordinal))
        {
            var size = SvgShape.GetSize(canvas);
            (scaleX, scaleY) = (size.Width / 100, size.Height / 100);
            value = value[percent.Length..];
        }
        else if (value.StartsWith(pixel, StringComparison.Ordinal))
        {
            value = value[pixel.Length..];
        }

        var numbers = new List<float>();
        foreach (var part in value.Split(','))
        {
            if (!float.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)) return null;
            numbers.Add(number);
        }

        return numbers is [_, _, > 0, > 0]
            ? SKRect.Create(numbers[0] * scaleX, numbers[1] * scaleY, numbers[2] * scaleX, numbers[3] * scaleY)
            : null;
    }
}
