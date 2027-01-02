using System.Globalization;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     A bar at the bottom left of a viewer that shows how long e.g. 5 cm are at the current zoom. Add it to the
///     <c>Overlays</c> of the viewer. Nothing is drawn if the real size of a visible canvas isn't known, or if the visible
///     canvases have different scales, since the bar would be wrong for some of them.
/// </summary>
public sealed class ScaleBar : IViewerOverlay
{
    // Facing pages are shown at the same height, and their measured sizes always differ a little.
    private const double Tolerance = 0.02;

    /// <summary>Color of the bar and its text.</summary>
    public SKColor Color { get; set; } = SKColors.White;

    /// <summary>Color behind the bar, which keeps it readable on any image.</summary>
    public SKColor Background { get; set; } = new(0, 0, 0, 160);

    /// <summary>The length that the bar doesn't exceed, in device-independent units.</summary>
    public double MaxLength { get; set; } = 160;

    /// <summary>Distance from the left and bottom edge of the viewer, in device-independent units.</summary>
    public double Margin { get; set; } = 16;

    /// <summary>Whether to show inches; null, the default, shows what the canvas uses.</summary>
    public bool? UseInches { get; set; }

    /// <inheritdoc />
    public void Paint(SKCanvas surface, OverlayContext context)
    {
        if (Measure(context) is not { } length) return;

        var unit = (float)context.Density;
        var (padding, tick, stroke) = (8 * unit, 6 * unit, 2 * unit);
        var text = $"{length.Value.ToString("0.######", CultureInfo.CurrentCulture)} {length.Unit}";

        using var font = new SKFont(SKTypeface.Default, 13 * unit);
        var width = Math.Max((float)length.Pixels, font.MeasureText(text));
        var height = font.Size + tick + 4 * unit;
        var left = (float)(Margin * context.Density) + padding;
        var bottom = (float)(context.Viewport.Height - Margin * context.Density) - padding;

        using var fill = new SKPaint { Color = Background, IsAntialias = true };
        surface.DrawRoundRect(SKRect.Create(left - padding, bottom - height - padding, width + 2 * padding, height + 2 * padding), 4 * unit, 4 * unit, fill);

        using var line = new SKPaint { Color = Color, IsStroke = true, StrokeWidth = stroke };
        var right = left + (float)length.Pixels;
        surface.DrawLine(left, bottom - stroke / 2, right, bottom - stroke / 2, line);
        surface.DrawLine(left + stroke / 2, bottom - tick, left + stroke / 2, bottom, line);
        surface.DrawLine(right - stroke / 2, bottom - tick, right - stroke / 2, bottom, line);

        using var ink = new SKPaint { Color = Color, IsAntialias = true };
        surface.DrawText(text, left, bottom - tick - 4 * unit, SKTextAlign.Left, font, ink);
    }

    /// <summary>Finds the longest round length that fits, e.g. to show the scale in another way.</summary>
    /// <returns>Null if there is no scale that is right for everything on display.</returns>
    public ScaleBarLength? Measure(OverlayContext context)
    {
        if (FindScale(context) is not { } scale) return null;

        var millimetersPerPixel = scale.Millimeters / context.Viewport.Scale;
        var maxMillimeters = MaxLength * context.Density * millimetersPerPixel;
        var (unit, unitMillimeters) = UseInches ?? scale.IsInches ? ("in", PhysicalUnit.Inch.Millimeters)
            : maxMillimeters < 10 ? ("mm", 1)
            : maxMillimeters < 1000 ? ("cm", 10)
            : ("m", 1000);

        var value = RoundDown(maxMillimeters / unitMillimeters);
        return value > 0 && !double.IsInfinity(value) ? new ScaleBarLength(value, unit, value * unitMillimeters / millimetersPerPixel) : null;
    }

    // Millimeters per content unit, which isn't a canvas unit if the canvas is shown next to others.
    private static (double Millimeters, bool IsInches)? FindScale(OverlayContext context)
    {
        (double Millimeters, bool IsInches)? result = null;
        foreach (var placement in context.View.FindCanvases(context.Viewport.VisibleRegion))
        {
            if (placement.Canvas.PhysicalDimensions is not { } service || placement.Canvas.Width is not (> 0 and var width)) return null;

            var millimeters = service.MillimetersPerCanvasUnit * width / placement.Bounds.Width;
            if (result is { } other && Math.Abs(millimeters / other.Millimeters - 1) > Tolerance) return null;

            result ??= (millimeters, service.PhysicalUnits == PhysicalUnit.Inch);
        }

        return result;
    }

    // 1, 2, or 5 times a power of ten
    private static double RoundDown(double value)
    {
        var power = Math.Pow(10, Math.Floor(Math.Log10(value)));
        var digit = value / power;
        return power * (digit >= 5 ? 5 : digit >= 2 ? 2 : 1);
    }
}
