using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>What both controls do with the canvases on display.</summary>
internal static class ViewContent
{
    /// <summary>Returns the images painted on the canvases, to notice changes.</summary>
    public static IReadOnlyList<CanvasImage> GetPaintedImages(CanvasView? view)
    {
        return view?.Canvases.SelectMany(x =>
        {
            try
            {
                return x.Canvas.GetPaintedImages();
            }
            catch (NotSupportedException)
            {
                return []; // loading reports it
            }
        }).ToList() ?? [];
    }

    /// <summary>Whether two views show the same canvases at the same places.</summary>
    public static bool HaveSameLayout(CanvasView? x, CanvasView? y)
    {
        var (first, second) = (x?.Canvases ?? [], y?.Canvases ?? []);
        return first.Count == second.Count && first.Zip(second).All(pair => ReferenceEquals(pair.First.Canvas, pair.Second.Canvas) && pair.First.Bounds == pair.Second.Bounds);
    }

    /// <summary>Draws outlines around parts of the canvases.</summary>
    /// <param name="surface">Where to draw.</param>
    /// <param name="view">The canvases on display.</param>
    /// <param name="viewport">What part of them is visible.</param>
    /// <param name="highlights">What to outline. Targets on other canvases are ignored.</param>
    /// <param name="color">The color of the outline.</param>
    /// <param name="density">Pixels per device-independent unit.</param>
    public static void PaintHighlights(SKCanvas surface, CanvasView? view, Viewport viewport, IReadOnlyList<CanvasTarget> highlights, SKColor color, double density)
    {
        if (view is null || viewport.IsEmpty || highlights.Count == 0) return;

        using var paint = new SKPaint { Color = color, IsStroke = true, StrokeWidth = (float)(3 * density), IsAntialias = true };
        foreach (var target in highlights)
            foreach (var placement in view.Canvases.Where(x => x.Canvas.Id == target.CanvasId))
            {
                var region = target.Region is { } part ? placement.ToContent(part) : placement.Bounds;
                var rect = SKRect.Create((float)((region.X - viewport.X) * viewport.Scale), (float)((region.Y - viewport.Y) * viewport.Scale),
                    (float)(region.Width * viewport.Scale), (float)(region.Height * viewport.Scale));
                // A point has no size, so a circle marks it.
                if (region is { Width: 0, Height: 0 }) surface.DrawCircle(rect.Left, rect.Top, (float)(8 * density), paint);
                else surface.DrawRect(rect, paint);
            }
    }

    /// <summary>Tells overlays what is on display. Returns null if that is nothing.</summary>
    public static OverlayContext? CreateOverlayContext(CanvasView? view, Viewport viewport, double density)
    {
        return view is null || viewport.IsEmpty ? null : new OverlayContext(view, viewport, density);
    }

    /// <summary>Draws what other packages or the application have added to the viewer.</summary>
    public static void PaintOverlays(SKCanvas surface, CanvasView? view, Viewport viewport, IReadOnlyCollection<IViewerOverlay> overlays, double density)
    {
        if (overlays.Count == 0 || CreateOverlayContext(view, viewport, density) is not { } context) return;

        foreach (var overlay in overlays)
        {
            var saved = surface.Save();
            try
            {
                overlay.Paint(surface, context);
            }
            finally
            {
                surface.RestoreToCount(saved);
            }
        }
    }
}
