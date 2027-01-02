using System.Runtime.CompilerServices;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     Marks the parts of the canvases that have annotations, such as comments, tags, and transcriptions. Add it to the
///     <c>Overlays</c> of a viewer. To show what an annotation says, pass clicks to <see cref="HitTest" /> and the result to
///     <see cref="AnnotationTextExtensions.GetText" />.
/// </summary>
/// <remarks>
///     Only the annotations in the manifest are shown. Annotation pages that the manifest merely links to aren't downloaded.
///     Annotations on a canvas as a whole have no place to mark.
/// </remarks>
public sealed class AnnotationOverlay : IViewerOverlay
{
    // Reading the shapes again for every frame would be too slow for pages with thousands of words.
    private readonly ConditionalWeakTable<CanvasPlacement, IReadOnlyList<AnnotationShape>> _shapes = new();

    /// <summary>Color of the outlines. The shapes are filled with a lighter tone of it.</summary>
    public SKColor Color { get; set; } = new(255, 193, 7);

    /// <summary>Color of the <see cref="Selected" /> annotation.</summary>
    public SKColor SelectedColor { get; set; } = new(0, 200, 255);

    /// <summary>How strongly the shapes are filled, from 0 for not at all to 1.</summary>
    public double FillOpacity { get; set; } = 0.15;

    /// <summary>Width of the outlines, in device-independent units.</summary>
    public double StrokeWidth { get; set; } = 2;

    /// <summary>The annotation that stands out, e.g. the one that was clicked.</summary>
    public Annotation? Selected { get; set; }

    /// <summary>Which annotations to show, e.g. only comments; null, the default, shows all.</summary>
    public Func<Annotation, bool>? Filter { get; set; }

    /// <inheritdoc />
    public void Paint(SKCanvas surface, OverlayContext context)
    {
        var unit = (float)context.Density;
        var width = (float)StrokeWidth * unit;
        var view = SKRect.Create((float)context.Viewport.Width, (float)context.Viewport.Height);

        using var fill = new SKPaint { IsAntialias = true };
        // A dark edge keeps the outlines visible on bright images.
        using var edge = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = width + 2 * unit, Color = new SKColor(0, 0, 0, 110) };
        using var line = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = width };

        foreach (var placement in context.View.FindCanvases(context.Viewport.VisibleRegion))
        {
            var shapes = GetShapes(placement);
            if (shapes.Count == 0) continue;

            var toScreen = ToScreen(placement, context.Viewport);
            foreach (var shape in shapes.Where(x => x.Annotation != Selected)) Draw(shape, Color);
            foreach (var shape in shapes.Where(x => x.Annotation == Selected)) Draw(shape, SelectedColor);

            void Draw(AnnotationShape shape, SKColor color)
            {
                var bounds = toScreen.MapRect(shape.Bounds);
                bounds.Inflate(12 * unit, 12 * unit);
                if (!bounds.IntersectsWith(view) || Filter?.Invoke(shape.Annotation) == false) return;

                line.Color = color;
                fill.Color = color.WithAlpha((byte)(Math.Clamp(FillOpacity, 0, 1) * color.Alpha));
                shape.Draw(surface, toScreen, 8 * unit, fill, edge, line);
            }
        }
    }

    /// <summary>
    ///     Finds the annotations at a point, the smallest first, so that a word is found before the line around it.
    /// </summary>
    /// <param name="view">The view on screen, e.g. from the viewer's click or tap event.</param>
    /// <param name="point">The point in the view's content coordinates, also from that event.</param>
    /// <param name="tolerance">
    ///     How far from a point or outline still counts, in content coordinates. For a distance on screen, divide it by the
    ///     <c>Scale</c> of the event.
    /// </param>
    /// <returns>The annotations that <see cref="Filter" /> lets through; empty if there is none.</returns>
    public IReadOnlyList<Annotation> HitTest(CanvasView view, ContentPoint point, double tolerance = 0)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        if (double.IsNaN(tolerance) || tolerance < 0) throw new ArgumentOutOfRangeException(nameof(tolerance));

        var hits = new List<AnnotationShape>();
        var area = new ContentRegion(point.X - tolerance, point.Y - tolerance, 2 * tolerance, 2 * tolerance);
        foreach (var placement in view.FindCanvases(area))
        {
            var position = placement.ToCanvas(point);
            var canvasTolerance = tolerance * SvgShape.GetSize(placement.Canvas).Width / placement.Bounds.Width;
            hits.AddRange(GetShapes(placement).Where(x => x.Contains(new SKPoint((float)position.X, (float)position.Y), (float)canvasTolerance)));
        }

        // Of two with the same size, the one drawn later is on top.
        return hits.AsEnumerable().Reverse().OrderBy(x => x.Bounds.Width * x.Bounds.Height).Select(x => x.Annotation)
            .Distinct().Where(x => Filter?.Invoke(x) != false).ToList().AsReadOnly();
    }

    /// <summary>
    ///     Reads the annotations of the canvases again. Call this after adding, removing, or changing one. The viewer draws the
    ///     overlay again when the view moves, or at once if the overlay is assigned to its place in <c>Overlays</c> again.
    /// </summary>
    public void Refresh()
    {
        _shapes.Clear();
    }

    private IReadOnlyList<AnnotationShape> GetShapes(CanvasPlacement placement)
    {
        return _shapes.GetValue(placement, static x => AnnotationShape.Find(x.Canvas));
    }

    private static SKMatrix ToScreen(CanvasPlacement placement, Viewport viewport)
    {
        var size = SvgShape.GetSize(placement.Canvas);
        return new SKMatrix
        {
            ScaleX = (float)(placement.Bounds.Width / size.Width * viewport.Scale),
            ScaleY = (float)(placement.Bounds.Height / size.Height * viewport.Scale),
            TransX = (float)((placement.Bounds.X - viewport.X) * viewport.Scale),
            TransY = (float)((placement.Bounds.Y - viewport.Y) * viewport.Scale),
            Persp2 = 1
        };
    }
}
