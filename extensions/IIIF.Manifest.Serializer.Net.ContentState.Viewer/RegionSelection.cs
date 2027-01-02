using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     Lets the user draw a rectangle on a page, and makes the rest darker. Add it to the <c>Overlays</c> of a viewer. Pass
///     the <see cref="Selected" /> part to <see cref="ContentLink.Create" />, <see cref="RegionImage" />, and
///     <see cref="Citation.Create" />.
/// </summary>
/// <remarks>
///     The viewer draws the overlay again when the user draws or the view moves. After changing a property, assign the overlay
///     to its place in <c>Overlays</c> again to see the change at once.
/// </remarks>
public sealed class RegionSelection : IInteractiveOverlay
{
    // Shorter drags are clicks. In device-independent units.
    private const double MinimumDrag = 4;

    private CanvasTarget? _selected;
    private Drawing? _drawing;

    /// <summary>
    ///     Whether dragging draws a rectangle. Otherwise, which is the default, it moves the content as usual, and the
    ///     selection stays visible.
    /// </summary>
    public bool IsDrawing { get; set; }

    /// <summary>
    ///     The selected part of a canvas, in whole canvas units; null if there is none. Set it to mark the
    ///     part that a link leads to. Clicking without dragging removes it while <see cref="IsDrawing" /> is true.
    /// </summary>
    public CanvasTarget? Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;

            _selected = value;
            SelectedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Color of the outline.</summary>
    public SKColor Color { get; set; } = SKColors.White;

    /// <summary>Width of the outline, in device-independent units.</summary>
    public double StrokeWidth { get; set; } = 2;

    /// <summary>What is drawn over everything but the selected part.</summary>
    public SKColor ShadeColor { get; set; } = new(0, 0, 0, 120);

    /// <summary>Raised when <see cref="Selected" /> has changed: when the user has finished drawing, or when it was set.</summary>
    public event EventHandler? SelectedChanged;

    /// <inheritdoc />
    public void Paint(SKCanvas surface, OverlayContext context)
    {
        if (surface is null) throw new ArgumentNullException(nameof(surface));
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (FindShownRegion(context) is not { } region) return;

        var viewport = context.Viewport;
        var rect = SKRect.Create(
            (float)((region.X - viewport.X) * viewport.Scale), (float)((region.Y - viewport.Y) * viewport.Scale),
            (float)(region.Width * viewport.Scale), (float)(region.Height * viewport.Scale));
        var unit = (float)context.Density;
        var width = (float)StrokeWidth * unit;

        surface.Save();
        surface.ClipRect(rect, SKClipOperation.Difference);
        using (var shade = new SKPaint { Color = ShadeColor }) surface.DrawRect(0, 0, (float)viewport.Width, (float)viewport.Height, shade);
        surface.Restore();

        // Outside of the selected part, so that nothing of it is hidden. A dark edge keeps the line visible on white.
        rect.Inflate(width / 2, width / 2);
        using var edge = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = width + 2 * unit, Color = new SKColor(0, 0, 0, 110) };
        using var line = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = width, Color = Color };
        surface.DrawRect(rect, edge);
        surface.DrawRect(rect, line);
    }

    bool IInteractiveOverlay.BeginDrag(OverlayContext context, double x, double y)
    {
        if (!IsDrawing) return false;

        // Starting a little beside a page is the easiest way to include its corner.
        var point = context.Viewport.ToContent(x, y);
        var placement = context.View.Canvases.OrderBy(canvas => GetDistance(canvas.Bounds, point)).First();
        _drawing = new Drawing(placement, Clamp(placement, point), x, y);
        return true;
    }

    void IInteractiveOverlay.Drag(OverlayContext context, double x, double y)
    {
        Draw(context, x, y);
    }

    void IInteractiveOverlay.EndDrag(OverlayContext context, double x, double y)
    {
        if (_drawing is null) return;

        Draw(context, x, y);
        var selected = _drawing.HasMoved && _drawing.Region is { } region ? new CanvasTarget(_drawing.Placement.Canvas.Id, region) : null;
        _drawing = null;
        Selected = selected;
    }

    void IInteractiveOverlay.CancelDrag()
    {
        _drawing = null;
    }

    private void Draw(OverlayContext context, double x, double y)
    {
        if (_drawing is not { } drawing) return;

        var tolerance = MinimumDrag * context.Density;
        if (Math.Abs(x - drawing.ScreenX) >= tolerance || Math.Abs(y - drawing.ScreenY) >= tolerance) drawing.HasMoved = true;

        // Whole units keep the link short. Every unit that was touched belongs to the region.
        var end = Clamp(drawing.Placement, context.Viewport.ToContent(x, y));
        var left = Math.Floor(Math.Min(drawing.Start.X, end.X));
        var top = Math.Floor(Math.Min(drawing.Start.Y, end.Y));
        var size = GetSize(drawing.Placement);
        var right = Math.Min(Math.Ceiling(Math.Max(drawing.Start.X, end.X)), size.X);
        var bottom = Math.Min(Math.Ceiling(Math.Max(drawing.Start.Y, end.Y)), size.Y);
        drawing.Region = right > left && bottom > top ? new ContentRegion(left, top, right - left, bottom - top) : null;
    }

    /// <summary>Returns what to outline, in content coordinates.</summary>
    private ContentRegion? FindShownRegion(OverlayContext context)
    {
        // The previous selection stays until it is clear that this isn't just a click.
        if (_drawing is { HasMoved: true } drawing) return drawing.Region is { } drawn ? drawing.Placement.ToContent(drawn) : null;
        if (Selected is not { } selected) return null;

        var placement = context.View.Canvases.FirstOrDefault(x => x.Canvas.Id == selected.CanvasId);
        return placement is null || selected.Region is not { } region ? null : placement.ToContent(region);
    }

    private static ContentPoint Clamp(CanvasPlacement placement, ContentPoint point)
    {
        var size = GetSize(placement);
        var position = placement.ToCanvas(point);
        return new ContentPoint(Math.Clamp(position.X, 0, size.X), Math.Clamp(position.Y, 0, size.Y));
    }

    /// <summary>Returns the lower right corner of the canvas in its own coordinates.</summary>
    private static ContentPoint GetSize(CanvasPlacement placement)
    {
        var corner = placement.ToCanvas(new ContentPoint(placement.Bounds.X + placement.Bounds.Width, placement.Bounds.Y + placement.Bounds.Height));
        return new ContentPoint(Math.Round(corner.X), Math.Round(corner.Y));
    }

    private static double GetDistance(ContentRegion bounds, ContentPoint point)
    {
        var x = point.X - Math.Clamp(point.X, bounds.X, bounds.X + bounds.Width);
        var y = point.Y - Math.Clamp(point.Y, bounds.Y, bounds.Y + bounds.Height);
        return x * x + y * y;
    }

    /// <summary>A rectangle that the user is drawing. It stays on the canvas where it began.</summary>
    private sealed class Drawing(CanvasPlacement placement, ContentPoint start, double screenX, double screenY)
    {
        public CanvasPlacement Placement { get; } = placement;

        /// <summary>On the canvas, so that it stays there if the user zooms in the meantime.</summary>
        public ContentPoint Start { get; } = start;

        public double ScreenX { get; } = screenX;

        public double ScreenY { get; } = screenY;

        public bool HasMoved { get; set; }

        public ContentRegion? Region { get; set; }
    }
}
