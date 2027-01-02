using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Tests.Viewer;

public class RegionSelectionTests
{
    // Two facing pages of 1000 x 1000 units, each 200 x 200 pixels on screen.
    private static readonly OverlayContext Context = CreateContext();

    [Fact]
    public void Dragging_Should_SelectWholeUnits_OnTheCanvasWhereItBegan()
    {
        var selection = new RegionSelection { IsDrawing = true };
        var changes = 0;
        selection.SelectedChanged += (_, _) => changes++;

        Drag(selection, 120.5, 50, 20, 100.1).Should().BeTrue();

        selection.Selected.Should().Be(new CanvasTarget("https://example.org/0", new ContentRegion(100, 250, 503, 251)));
        changes.Should().Be(1);

        Drag(selection, 250, -10, 50, 1000);
        selection.Selected.Should().Be(new CanvasTarget("https://example.org/1", new ContentRegion(0, 0, 250, 1000)), "it can't leave the page");
    }

    [Fact]
    public void Dragging_Should_MoveTheContent_UnlessDrawing()
    {
        var selection = new RegionSelection();

        Drag(selection, 20, 50, 120, 100).Should().BeFalse();

        selection.Selected.Should().BeNull();
    }

    [Fact]
    public void Click_Should_RemoveTheSelection_AndCancelingKeepsIt()
    {
        var target = new CanvasTarget("https://example.org/0", new ContentRegion(1, 2, 3, 4));
        var selection = new RegionSelection { IsDrawing = true, Selected = target };
        IInteractiveOverlay overlay = selection;

        overlay.BeginDrag(Context, 50, 50);
        overlay.Drag(Context, 100, 100);
        overlay.CancelDrag();
        overlay.EndDrag(Context, 100, 100);
        selection.Selected.Should().Be(target);

        Drag(selection, 50, 50, 52, 51);
        selection.Selected.Should().BeNull();
    }

    [Fact]
    public void Paint_Should_ShadeEverythingButTheSelection()
    {
        var selection = new RegionSelection { Selected = new CanvasTarget("https://example.org/1", new ContentRegion(250, 250, 500, 500)) };

        using var bitmap = Paint(selection);

        bitmap.GetPixel(300, 100).Should().Be(SKColors.Red);
        bitmap.GetPixel(251, 100).Should().Be(SKColors.Red, "the outline is outside");
        bitmap.GetPixel(249, 100).Should().Be(SKColors.White);
        bitmap.GetPixel(100, 100).Red.Should().BeLessThan(150);

        selection.Selected = new CanvasTarget("https://example.org/other", new ContentRegion(250, 250, 500, 500));
        using var other = Paint(selection);
        other.GetPixel(100, 100).Should().Be(SKColors.Red);
    }

    [Fact]
    public void Paint_Should_ShowWhatIsBeingDrawn()
    {
        var selection = new RegionSelection { IsDrawing = true };
        IInteractiveOverlay overlay = selection;

        overlay.BeginDrag(Context, 50, 50);
        overlay.Drag(Context, 150, 150);

        using var bitmap = Paint(selection);
        bitmap.GetPixel(100, 100).Should().Be(SKColors.Red);
        bitmap.GetPixel(300, 100).Red.Should().BeLessThan(150);
        selection.Selected.Should().BeNull("the user hasn't finished");
    }

    private static bool Drag(IInteractiveOverlay overlay, double fromX, double fromY, double toX, double toY)
    {
        if (!overlay.BeginDrag(Context, fromX, fromY)) return false;

        overlay.Drag(Context, (fromX + toX) / 2, (fromY + toY) / 2);
        overlay.EndDrag(Context, toX, toY);
        return true;
    }

    private static SKBitmap Paint(RegionSelection selection)
    {
        var bitmap = new SKBitmap(400, 200);
        using var surface = new SKCanvas(bitmap);
        surface.Clear(SKColors.Red);
        selection.Paint(surface, Context);
        return bitmap;
    }

    private static OverlayContext CreateContext()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book")).AddBehavior(new Behavior("paged"));
        for (var i = -1; i < 2; i++) manifest.AddItem(new Canvas($"https://example.org/{i}", new Label($"{i}"), 1000, 1000));
        var navigator = new CanvasNavigator(manifest);
        navigator.GoTo("https://example.org/0");
        return new OverlayContext(navigator.CurrentView!, new Viewport(0, 0, 0.2, 400, 200), 1);
    }
}
