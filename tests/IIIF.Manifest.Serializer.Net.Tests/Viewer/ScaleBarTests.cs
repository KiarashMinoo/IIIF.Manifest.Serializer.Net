using System;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Tests.Viewer;

public class ScaleBarTests
{
    // At scale 1, the default of 160 units is the longest bar.
    [Theory]
    [InlineData(0.5, "mm", 1, 5, "cm", 100)]
    [InlineData(0.5, "mm", 10, 5, "mm", 100)]
    [InlineData(0.5, "mm", 1000, 0.05, "mm", 100)]
    [InlineData(1, "cm", 1, 1, "m", 100)]
    [InlineData(0.01, "in", 1, 1, "in", 100)]
    public void Measure_Should_FindARoundLength(double physicalScale, string unit, double zoom, double value, string barUnit, double pixels)
    {
        PhysicalUnit.TryParse(unit, out var parsed).Should().BeTrue();

        var length = new ScaleBar().Measure(CreateContext(zoom, CreateCanvas(0).SetPhysicalDimensions(physicalScale, parsed!)))!.Value;

        length.Value.Should().BeApproximately(value, 1e-9);
        length.Unit.Should().Be(barUnit);
        length.Pixels.Should().BeApproximately(pixels, 1e-6);
    }

    [Fact]
    public void Measure_WithUseInches_Converts()
    {
        var context = CreateContext(1, CreateCanvas(0).SetPhysicalDimensions(0.254, PhysicalUnit.Millimeter));

        new ScaleBar { UseInches = true }.Measure(context)!.Value.Should().Match<ScaleBarLength>(x => x.Unit == "in" && Math.Abs(x.Value - 1) < 1e-9 && Math.Abs(x.Pixels - 100) < 1e-6);
    }

    [Fact]
    public void Measure_OfPagesWithDifferentPixelSizes_UsesTheSizeOnScreen()
    {
        // Both pages are 100 mm high, but the second was scanned at twice the resolution.
        var context = CreateContext(1, CreateCanvas(0).SetPhysicalDimensions(0.1, PhysicalUnit.Millimeter), CreateCanvas(1, 2000).SetPhysicalDimensions(0.05, PhysicalUnit.Millimeter));

        context.View.Canvases.Should().HaveCount(2);
        var millimetersPerPixel = 100 / context.View.Height;
        var length = new ScaleBar().Measure(context)!.Value;
        var millimeters = length.Value * (length.Unit == "cm" ? 10 : 1);
        length.Pixels.Should().BeApproximately(millimeters / millimetersPerPixel, 1e-6);
    }

    [Fact]
    public void Measure_WithoutAScaleThatIsRightForAllCanvases_IsNull()
    {
        new ScaleBar().Measure(CreateContext(1, CreateCanvas(0))).Should().BeNull();
        new ScaleBar().Measure(CreateContext(1, CreateCanvas(0).SetPhysicalDimensions(1, PhysicalUnit.Millimeter), CreateCanvas(1))).Should().BeNull();
        new ScaleBar().Measure(CreateContext(1, CreateCanvas(0).SetPhysicalDimensions(1, PhysicalUnit.Millimeter), CreateCanvas(1).SetPhysicalDimensions(2, PhysicalUnit.Millimeter)))
            .Should().BeNull();
    }

    [Fact]
    public void Paint_Should_DrawOnlyAtTheBottomLeft()
    {
        using var bitmap = Paint(CreateContext(1, CreateCanvas(0).SetPhysicalDimensions(0.5, PhysicalUnit.Millimeter)));

        // The bar is 100 pixels long and starts after the margin and padding of 16 + 8.
        bitmap.GetPixel(60, 300 - 16 - 8 - 1).Should().Be(SKColors.White);
        bitmap.GetPixel(60, 100).Should().Be(SKColors.Red);
        bitmap.GetPixel(300, 275).Should().Be(SKColors.Red);
    }

    [Fact]
    public void Paint_WithoutScale_DrawsNothing()
    {
        using var bitmap = Paint(CreateContext(1, CreateCanvas(0)));

        bitmap.Pixels.Should().OnlyContain(x => x == SKColors.Red);
    }

    private static SKBitmap Paint(OverlayContext context)
    {
        var bitmap = new SKBitmap(400, 300);
        using var surface = new SKCanvas(bitmap);
        surface.Clear(SKColors.Red);
        new ScaleBar().Paint(surface, context);
        return bitmap;
    }

    private static Canvas CreateCanvas(int index, int size = 1000)
    {
        return new Canvas($"https://example.org/canvas/{index}", new Label($"{index}"), size, size);
    }

    private static OverlayContext CreateContext(double zoom, params Canvas[] canvases)
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        foreach (var canvas in canvases) manifest.AddItem(canvas);

        // A scroll shows all canvases in one view.
        var view = new CanvasNavigator(manifest, layoutMode: canvases.Length > 1 ? CanvasLayoutMode.Continuous : CanvasLayoutMode.Individuals).CurrentView!;
        return new OverlayContext(view, new Viewport(0, 0, zoom, canvases.Length > 1 ? view.Width : 400, canvases.Length > 1 ? view.Height : 300), 1);
    }
}
