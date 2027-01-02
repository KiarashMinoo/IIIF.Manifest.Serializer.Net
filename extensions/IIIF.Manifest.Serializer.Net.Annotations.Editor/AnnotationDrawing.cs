using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     Lets the user draw a shape on a page, asks for its text, and adds both to the manifest as an annotation, in one step
///     of the document's history. Add it to the <c>Overlays</c> of the editor's viewer.
/// </summary>
/// <remarks>
///     It only shows what is being drawn. To see the annotations of the manifest, add an <c>AnnotationOverlay</c> from the
///     package <c>Annotations.Viewer</c> too. Use it from the UI thread.
/// </remarks>
public sealed class AnnotationDrawing : IInteractiveOverlay
{
    // Shorter drags are clicks. In device-independent units.
    private const double MinimumDrag = 4;

    private readonly Func<EditorDocument?> _getDocument;
    private readonly Func<CanvasTarget, Task<string?>> _askForText;

    // The corners of the polygon so far, or the one where the rectangle begins. In whole units of the canvas, so that they
    // stay in place when the user zooms or the viewer arranges the canvases again.
    private readonly List<ContentPoint> _corners = [];
    private Canvas? _canvas;

    // Where the pointer is pressed, which isn't a corner before it is released.
    private ContentPoint? _pointer;
    private (double X, double Y) _start;
    private bool _hasMoved;

    // Stays visible while the user enters the text.
    private DrawnShape? _finished;

    /// <summary>Creates an overlay that draws nothing until <see cref="Tool" /> is set.</summary>
    /// <param name="getDocument">Returns the document to change, e.g. <c>() => editor.Document</c>.</param>
    /// <param name="askForText">
    ///     Asks the user for the text of a shape, e.g. in a dialog, and returns null if the user cancels. The target is the
    ///     rectangle around the shape. Without a text, nothing is added. Exceptions aren't caught.
    /// </param>
    public AnnotationDrawing(Func<EditorDocument?> getDocument, Func<CanvasTarget, Task<string?>> askForText)
    {
        _getDocument = getDocument ?? throw new ArgumentNullException(nameof(getDocument));
        _askForText = askForText ?? throw new ArgumentNullException(nameof(askForText));
    }

    /// <summary>
    ///     Raised when the drawing looks different and the viewer can't know it. Assign the overlay to its place in
    ///     <c>Overlays</c> again to draw it.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>What to draw; by default nothing. It stays the same after a shape is finished. Changing it drops an unfinished shape.</summary>
    public AnnotationTool Tool
    {
        get;
        set
        {
            if (field == value) return;

            field = value;
            Cancel();
        }
    }

    /// <summary>
    ///     Whether the document can keep annotations. Presentation API 2.x can only refer to lists of them that are published
    ///     somewhere else, so they would be lost when it is saved. Until its version is 3.0, dragging moves the page.
    /// </summary>
    public bool CanDraw => _getDocument() is { Version: IiifPresentationVersion.V3_0 };

    /// <summary>Whether the polygon has enough corners for <see cref="Finish" />.</summary>
    public bool CanFinish => Tool == AnnotationTool.Polygon && _corners.Count >= 3 && HasArea(_corners);

    /// <summary>Color of the lines.</summary>
    public SKColor Color { get; set; } = new(0, 200, 255);

    /// <summary>Width of the lines, in device-independent units.</summary>
    public double StrokeWidth { get; set; } = 2;

    /// <summary>How close to a corner a click has to be to finish the polygon there, in device-independent units.</summary>
    public double Tolerance { get; set; } = 10;

    /// <summary>Finishes the polygon, e.g. for the Enter key or a button. Does nothing unless <see cref="CanFinish" /> is true.</summary>
    public void Finish()
    {
        if (CanFinish) Complete(new DrawnShape(_canvas!, _corners.ToArray(), false));
    }

    /// <summary>Takes back the last corner of the unfinished polygon, e.g. for the Backspace key.</summary>
    /// <returns>False if there is none.</returns>
    public bool RemoveLastCorner()
    {
        if (Tool != AnnotationTool.Polygon || _corners.Count == 0) return false;

        _corners.RemoveAt(_corners.Count - 1);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Drops the unfinished shape, e.g. for the Escape key. The <see cref="Tool" /> stays.</summary>
    public void Cancel()
    {
        Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Paint(SKCanvas surface, OverlayContext context)
    {
        if (surface is null) throw new ArgumentNullException(nameof(surface));
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (FindPlacement(context, _finished?.Canvas ?? _canvas) is not { } placement) return;

        var corners = (_finished?.Corners ?? GetShownCorners()).Select(x => ToScreen(context, placement, x)).ToArray();
        if (corners.Length == 0) return;

        var unit = (float)context.Density;
        var width = (float)StrokeWidth * unit;
        // A dark edge keeps the lines visible on bright images.
        using var edge = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = width + 2 * unit, Color = new SKColor(0, 0, 0, 110) };
        using var line = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = width, Color = Color };
        using var fill = new SKPaint { IsAntialias = true, Color = Color.WithAlpha((byte)(Color.Alpha * 0.15)) };
        using var dot = new SKPaint { IsAntialias = true, Color = Color };

        var isClosed = _finished is not null || Tool == AnnotationTool.Rectangle;
        using var builder = new SKPathBuilder();
        builder.AddPoly(corners, isClosed);
        using var path = builder.Detach();
        surface.DrawPath(path, fill);
        surface.DrawPath(path, edge);
        surface.DrawPath(path, line);
        if (isClosed) return;

        // The first corner is larger, because clicking it finishes the polygon.
        for (var i = 0; i < corners.Length; i++)
        {
            var radius = (i == 0 ? 6 : 4) * unit;
            surface.DrawCircle(corners[i], radius, edge);
            surface.DrawCircle(corners[i], radius, dot);
        }
    }

    bool IInteractiveOverlay.BeginDrag(OverlayContext context, double x, double y)
    {
        // While the user enters a text, the content can be moved, but there can't be a second shape.
        if (Tool == AnnotationTool.None || _finished is not null || !CanDraw) return false;

        // The polygon is given up when the user goes on drawing on another page.
        if (Tool == AnnotationTool.Rectangle || _corners.Count == 0 || FindPlacement(context, _canvas) is null)
        {
            Clear();
            // Starting a little beside a page is the easiest way to include its corner.
            var point = context.Viewport.ToContent(x, y);
            _canvas = context.View.Canvases.OrderBy(canvas => GetDistance(canvas.Bounds, point)).First().Canvas;
        }

        _start = (x, y);
        _hasMoved = false;
        Move(context, x, y);
        if (Tool == AnnotationTool.Rectangle) _corners.Add(_pointer!.Value);
        return true;
    }

    void IInteractiveOverlay.Drag(OverlayContext context, double x, double y)
    {
        Move(context, x, y);
    }

    void IInteractiveOverlay.EndDrag(OverlayContext context, double x, double y)
    {
        if (_pointer is null) return;

        Move(context, x, y);
        if (_pointer is not { } corner) return;

        if (Tool == AnnotationTool.Rectangle)
        {
            var corners = _hasMoved ? GetShownCorners() : [];
            if (corners.Count > 0 && HasArea(corners)) Complete(new DrawnShape(_canvas!, corners, true));
            else Clear();
            return;
        }

        _pointer = null;
        // The second click of a double-click is at the last corner.
        if (_corners.Count > 0 && (IsNear(_corners[^1]) || (_corners.Count >= 3 && IsNear(_corners[0])))) Finish();
        else _corners.Add(corner);

        bool IsNear(ContentPoint other)
        {
            var position = ToScreen(context, FindPlacement(context, _canvas)!, other);
            var (deltaX, deltaY) = (position.X - x, position.Y - y);
            return Math.Sqrt(deltaX * deltaX + deltaY * deltaY) <= Tolerance * context.Density;
        }
    }

    void IInteractiveOverlay.CancelDrag()
    {
        // The corners that were set before stay, so that the user can zoom with two fingers in between.
        _pointer = null;
        if (Tool == AnnotationTool.Rectangle) Clear();
    }

    private async void Complete(DrawnShape shape)
    {
        var document = _getDocument();
        Clear();
        _finished = shape;
        Changed?.Invoke(this, EventArgs.Empty);
        try
        {
            var text = await _askForText(new CanvasTarget(shape.Canvas.Id, shape.Bounds));
            if (string.IsNullOrWhiteSpace(text)) return;

            // A dialog that isn't modal lets the user open another document or remove the page.
            if (document is null || document != _getDocument() || document.Resource is not Manifest manifest || !manifest.Items.Any(x => ReferenceEquals(x, shape.Canvas))) return;

            document.History.Execute(shape.CreateCommand(text.Trim()));
        }
        finally
        {
            _finished = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Clear()
    {
        _corners.Clear();
        _canvas = null;
        _pointer = null;
    }

    private void Move(OverlayContext context, double x, double y)
    {
        // Another page is shown, or the shape was dropped while the button is still pressed.
        if (FindPlacement(context, _canvas) is not { } placement)
        {
            _pointer = null;
            return;
        }

        var tolerance = MinimumDrag * context.Density;
        if (Math.Abs(x - _start.X) >= tolerance || Math.Abs(y - _start.Y) >= tolerance) _hasMoved = true;

        var position = placement.ToCanvas(context.Viewport.ToContent(x, y));
        var size = placement.ToCanvas(new ContentPoint(placement.Bounds.X + placement.Bounds.Width, placement.Bounds.Y + placement.Bounds.Height));
        _pointer = new ContentPoint(Math.Clamp(Math.Round(position.X), 0, Math.Round(size.X)), Math.Clamp(Math.Round(position.Y), 0, Math.Round(size.Y)));
    }

    /// <summary>Returns the corners including the one at the pointer.</summary>
    private IReadOnlyList<ContentPoint> GetShownCorners()
    {
        if (_pointer is not { } end) return _corners;
        if (Tool != AnnotationTool.Rectangle) return [.. _corners, end];
        if (_corners.Count == 0) return [];

        var start = _corners[0];
        return [start, new ContentPoint(end.X, start.Y), end, new ContentPoint(start.X, end.Y)];
    }

    private static bool HasArea(IReadOnlyList<ContentPoint> corners)
    {
        // Corners on one line have none, in whatever direction it goes.
        var (first, second) = (corners[0], corners.FirstOrDefault(x => x != corners[0]));
        return corners.Any(x => (second.X - first.X) * (x.Y - first.Y) != (second.Y - first.Y) * (x.X - first.X));
    }

    private static CanvasPlacement? FindPlacement(OverlayContext context, Canvas? canvas)
    {
        return canvas is null ? null : context.View.Canvases.FirstOrDefault(x => ReferenceEquals(x.Canvas, canvas));
    }

    private static SKPoint ToScreen(OverlayContext context, CanvasPlacement placement, ContentPoint corner)
    {
        var (viewport, content) = (context.Viewport, placement.ToContent(new ContentRegion(corner.X, corner.Y, 0, 0)));
        return new SKPoint((float)((content.X - viewport.X) * viewport.Scale), (float)((content.Y - viewport.Y) * viewport.Scale));
    }

    private static double GetDistance(ContentRegion bounds, ContentPoint point)
    {
        var x = point.X - Math.Clamp(point.X, bounds.X, bounds.X + bounds.Width);
        var y = point.Y - Math.Clamp(point.Y, bounds.Y, bounds.Y + bounds.Height);
        return x * x + y * y;
    }
}
