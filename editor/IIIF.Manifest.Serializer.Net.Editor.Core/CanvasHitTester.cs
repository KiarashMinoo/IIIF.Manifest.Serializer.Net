using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Shared.Selectors;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     Finds what is at a point of a <see cref="CanvasView" />.
/// </summary>
public static class CanvasHitTester
{
    /// <summary>
    ///     Returns everything at a point, topmost first and ending with the canvas; empty beside the canvases.
    /// </summary>
    /// <remarks>
    ///     Annotations on a part of the canvas come first, then the painted content, then annotations on the canvas as
    ///     a whole, which have no place of their own. Within each group, later ones are on top. Annotations with an
    ///     <see cref="SvgSelector" /> aren't found, because their shape isn't evaluated.
    /// </remarks>
    /// <param name="view">The view on screen, e.g. <see cref="CanvasNavigator.CurrentView" />.</param>
    /// <param name="point">The point in the view's content coordinates, e.g. from <c>Viewport.ToContent</c>.</param>
    /// <param name="tolerance">
    ///     How far from the point a point annotation may be, in content coordinates. For a distance on screen, divide
    ///     it by the scale of the viewport.
    /// </param>
    public static IReadOnlyList<CanvasHit> HitTest(this CanvasView view, ContentPoint point, double tolerance = 0)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        if (!(tolerance >= 0)) throw new ArgumentOutOfRangeException(nameof(tolerance));
        if (view.Canvases.FirstOrDefault(x => Contains(x.Bounds, point)) is not { } placement) return [];

        var canvas = placement.Canvas;
        var size = CanvasGeometry.GetSize(canvas);
        var whole = new ContentRegion(0, 0, size.Width, size.Height);
        var scale = size.Width / placement.Bounds.Width;
        var position = placement.ToCanvas(point);

        var onParts = new List<CanvasHit>();
        var onWhole = new List<CanvasHit>();
        foreach (var (page, annotation) in GetAnnotations(canvas.Annotations))
        {
            var regions = annotation.Targets.Where(x => IsOnCanvas(x, canvas)).Select(x => FindRegion(x, canvas)).OfType<TargetRegion>().ToList();
            // Of several targets, the one under the point matters.
            if (regions.Where(x => x.Region is not null).Select(x => x.Region!.Value).Where(Matches).Select(x => (ContentRegion?)x).FirstOrDefault() is { } region)
                onParts.Add(new CanvasHit(canvas, page, annotation, region, position));
            else if (regions.Any(x => x.Region is null))
                onWhole.Add(new CanvasHit(canvas, page, annotation, whole, position));
        }

        // Placed like the viewer does: by the first target, and on the whole canvas if that names no region.
        var painted = from x in GetAnnotations(canvas.Items.OfType<AnnotationPage>())
            let region = x.Annotation.Targets.FirstOrDefault() is { } target ? FindRegion(target, canvas)?.Region : null
            where Matches(region ?? whole)
            select new CanvasHit(canvas, x.Page, x.Annotation, region ?? whole, position);

        return onParts.AsEnumerable().Reverse()
            .Concat(painted.Reverse())
            .Concat(onWhole.AsEnumerable().Reverse())
            .Append(new CanvasHit(canvas, null, null, whole, position))
            .ToList().AsReadOnly();

        bool Matches(ContentRegion region)
        {
            if (region is not { Width: 0, Height: 0 }) return Contains(region, position);

            var (x, y) = (region.X - position.X, region.Y - position.Y);
            return Math.Sqrt(x * x + y * y) <= tolerance * scale;
        }
    }

    /// <summary>Returns the part of the canvas an annotation is on, or null if that is all of it, or unknown.</summary>
    internal static ContentRegion? FindRegion(Annotation annotation, Canvas canvas)
    {
        return annotation.Targets.Where(x => IsOnCanvas(x, canvas)).Select(x => FindRegion(x, canvas)?.Region).FirstOrDefault(x => x is not null);
    }

    // Null if the region can't be determined. A TargetRegion without a region stands for the whole canvas.
    private static TargetRegion? FindRegion(AnnotationTarget target, Canvas canvas)
    {
        // Of several selectors, a rectangle beside an outline is good enough.
        return (target.Selectors.FirstOrDefault(x => x is not SvgSelector) ?? target.Selector) switch
        {
            SvgSelector => null,
            PointSelector { X: { } x, Y: { } y } => new TargetRegion(new ContentRegion(x, y, 0, 0)),
            FragmentSelector selector => new TargetRegion(CanvasGeometry.ParseRegion(selector.Value, canvas)),
            _ => new TargetRegion(CanvasGeometry.ParseRegion(CanvasGeometry.SplitFragment(target.SourceId).Fragment, canvas))
        };
    }

    private static bool IsOnCanvas(AnnotationTarget target, Canvas canvas)
    {
        return CanvasGeometry.SplitFragment(target.SourceId).Id == canvas.Id;
    }

    private static IEnumerable<(AnnotationPage Page, Annotation Annotation)> GetAnnotations(IEnumerable<AnnotationPage> pages)
    {
        return pages.SelectMany(page => page.Items.OfType<Annotation>().Select(x => (page, x)));
    }

    // Without the far edges, so that a point between two facing pages is on one of them only.
    private static bool Contains(ContentRegion region, ContentPoint point)
    {
        return point.X >= region.X && point.X < region.X + region.Width &&
               point.Y >= region.Y && point.Y < region.Y + region.Height;
    }

    private sealed record TargetRegion(ContentRegion? Region);
}
