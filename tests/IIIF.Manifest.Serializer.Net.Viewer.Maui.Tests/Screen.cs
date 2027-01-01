using System;
using System.Threading.Tasks;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Viewer.Tests;
using SkiaSharp;
using SkiaSharp.Views.Maui;

namespace IIIF.Manifests.Serializer.Viewer.Maui.Tests;

/// <summary>
///     Draws a viewer to memory and touches it, like a device with a screen of 400 x 300 pixels.
/// </summary>
internal sealed class Screen : IDisposable
{
    private readonly SKBitmap _bitmap = new(400, 300);
    private readonly SKCanvas _canvas;

    private Screen(IiifManifestViewer viewer)
    {
        Viewer = viewer;
        _canvas = new SKCanvas(_bitmap);
    }

    public IiifManifestViewer Viewer { get; }

    public static async Task<Screen> ShowAsync(IiifManifestViewer viewer)
    {
        var screen = new Screen(viewer);
        viewer.Attach();
        await screen.WaitUntilIdleAsync();
        return screen;
    }

    public static ViewerConnection CreateConnection(FakeImages images)
    {
        return new ViewerConnection(new CanvasImageLoader(new TileSourceResolver(images)), images);
    }

    public async Task WaitUntilIdleAsync()
    {
        // Painting requests tiles, and a scroll requests canvases a moment after that.
        for (var i = 0; i < 3; i++)
        {
            Paint();
            await Task.Yield();
            await UiThread.WaitUntilAsync(() => Viewer.IsIdle, "everything is loaded");
        }

        Paint();
    }

    public void Paint()
    {
        Viewer.Paint(_canvas, _bitmap.Width, _bitmap.Height);
    }

    /// <summary>Returns the color at a position given as a fraction of the size.</summary>
    public SKColor GetColor(double x, double y)
    {
        return _bitmap.GetPixel((int)(_bitmap.Width * x), (int)(_bitmap.Height * y));
    }

    public void Touch(SKTouchAction action, double x, double y, int milliseconds, long id = 0, SKTouchDeviceType device = SKTouchDeviceType.Touch, bool inContact = true, int wheel = 0)
    {
        var e = new SKTouchEventArgs(id, action, SKMouseButton.Left, device, new SKPoint((float)x, (float)y), inContact, wheel);
        Viewer.HandleTouch(e, TimeSpan.FromMilliseconds(milliseconds));
        e.Handled.Should().BeTrue("the platform doesn't report the rest of the gesture otherwise");
    }

    /// <summary>Moves one finger within 100 ms.</summary>
    public void Swipe(double fromX, double fromY, double toX, double toY, SKTouchDeviceType device = SKTouchDeviceType.Touch)
    {
        Touch(SKTouchAction.Pressed, fromX, fromY, 0, device: device);
        for (var i = 1; i <= 10; i++) Touch(SKTouchAction.Moved, fromX + (toX - fromX) * i / 10, fromY + (toY - fromY) * i / 10, i * 10, device: device);
        Touch(SKTouchAction.Released, toX, toY, 101, device: device, inContact: false);
    }

    public void Tap(double x, double y)
    {
        Touch(SKTouchAction.Pressed, x, y, 0);
        Touch(SKTouchAction.Released, x, y, 80, inContact: false);
    }

    public void Dispose()
    {
        Viewer.Detach();
        _canvas.Dispose();
        _bitmap.Dispose();
    }
}
