using System;
using System.Threading.Tasks;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Viewer.Tests;
using SkiaSharp.Views.Maui;
using Xunit;
using Manifest = IIIF.Manifests.Serializer.Nodes.Manifest;

namespace IIIF.Manifests.Serializer.Viewer.Maui.Tests;

public class TouchTests
{
    private static Task RunAsync(Manifest manifest, Func<Screen, Task> test)
    {
        return UiThread.RunAsync(async () =>
        {
            using var screen = await Screen.ShowAsync(new IiifManifestViewer { Connection = Screen.CreateConnection(new FakeImages()), Manifest = manifest });
            await test(screen);
        });
    }

    private static Task RunAsync(Manifest manifest, Action<Screen> test)
    {
        return RunAsync(manifest, screen =>
        {
            test(screen);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Drag_Should_MoveTheImageWithTheFinger_AndCoast()
    {
        return RunAsync(FakeImages.CreateManifest(2), async screen =>
        {
            var viewer = screen.Viewer;
            viewer.ZoomBy(8);
            var before = viewer.Viewport;

            screen.Touch(SKTouchAction.Pressed, 200, 150, 0);
            screen.Touch(SKTouchAction.Moved, 170, 140, 30);

            var after = viewer.Viewport;
            after.X.Should().BeApproximately(before.X + 30 / before.Scale, 1e-6);
            after.Y.Should().BeApproximately(before.Y + 10 / before.Scale, 1e-6);

            screen.Touch(SKTouchAction.Released, 170, 140, 31, inContact: false);
            await UiThread.WaitUntilAsync(() => viewer.Viewport.X > after.X + 5, "the image moves on");

            screen.Touch(SKTouchAction.Pressed, 395, 150, 500);
            var held = viewer.Viewport;
            await Task.Delay(60);
            viewer.Viewport.Should().Be(held, "a finger stops the image");
            screen.Touch(SKTouchAction.Released, 395, 150, 560, inContact: false);
            viewer.CurrentIndex.Should().Be(0);
        });
    }

    [Fact]
    public Task Pinch_Should_ZoomBetweenTheFingers_AndNotJumpWhenOneIsLifted()
    {
        return RunAsync(FakeImages.CreateManifest(2), screen =>
        {
            var viewer = screen.Viewer;
            viewer.ZoomBy(4);
            var before = viewer.Viewport;

            screen.Touch(SKTouchAction.Pressed, 150, 150, 0, 1);
            screen.Touch(SKTouchAction.Pressed, 250, 150, 10, 2);
            viewer.Viewport.Should().Be(before, "a further finger doesn't move anything");
            // Platforms report one finger at a time.
            screen.Touch(SKTouchAction.Moved, 100, 150, 20, 1);
            screen.Touch(SKTouchAction.Moved, 300, 150, 20, 2);

            var after = viewer.Viewport;
            after.Scale.Should().BeApproximately(before.Scale * 2, 1e-9);
            after.ToContent(200, 150).X.Should().BeApproximately(before.ToContent(200, 150).X, 1e-6);
            after.ToContent(200, 150).Y.Should().BeApproximately(before.ToContent(200, 150).Y, 1e-6);

            screen.Touch(SKTouchAction.Released, 100, 150, 30, 1, inContact: false);
            viewer.Viewport.Should().Be(after);
            screen.Touch(SKTouchAction.Moved, 290, 150, 40, 2);
            viewer.Viewport.X.Should().BeApproximately(after.X + 10 / after.Scale, 1e-6);
            viewer.CurrentIndex.Should().Be(0);
        });
    }

    [Theory]
    [InlineData("left-to-right", -1, 0)]
    [InlineData("right-to-left", 1, 0)]
    [InlineData("top-to-bottom", 0, -1)]
    [InlineData("bottom-to-top", 0, 1)]
    public Task Swipe_Should_TurnThePage_InTheViewingDirection(string direction, int x, int y)
    {
        var manifest = FakeImages.CreateManifest(3);
        manifest.SetViewingDirection(new ViewingDirection(direction));
        return RunAsync(manifest, screen =>
        {
            screen.Swipe(200, 150, 200 + 100 * x, 150 + 100 * y);
            screen.Viewer.CurrentIndex.Should().Be(1);

            screen.Swipe(200, 150, 200 + 100 * y, 150 + 100 * x);
            screen.Viewer.CurrentIndex.Should().Be(1, "this is across the reading direction");

            screen.Swipe(200, 150, 200 - 100 * x, 150 - 100 * y);
            screen.Viewer.CurrentIndex.Should().Be(0);
        });
    }

    [Fact]
    public Task Swipe_Should_OnlyTurnThePage_WhenThereIsNothingLeftToSee()
    {
        return RunAsync(FakeImages.CreateManifest(3), async screen =>
        {
            screen.Viewer.ZoomBy(4);
            screen.Swipe(300, 150, 200, 150);
            screen.Viewer.CurrentIndex.Should().Be(0, "the image moves instead");

            for (var i = 0; i < 20; i++) screen.Swipe(390, 150, 10, 150);
            screen.Viewer.CurrentIndex.Should().BeGreaterThan(0, "the edge was reached");
            await screen.WaitUntilIdleAsync();
        });
    }

    [Fact]
    public Task ShortOrMouseMovements_Should_NotTurnThePage()
    {
        return RunAsync(FakeImages.CreateManifest(3), screen =>
        {
            screen.Swipe(200, 150, 170, 150);
            screen.Swipe(200, 150, 100, 150, SKTouchDeviceType.Mouse);
            screen.Viewer.CurrentIndex.Should().Be(0);

            screen.Swipe(200, 150, 100, 150, SKTouchDeviceType.Pen);
            screen.Viewer.CurrentIndex.Should().Be(1);
        });
    }

    [Fact]
    public Task Tap_Should_TurnThePage_NearTheEdgeOnly()
    {
        return RunAsync(FakeImages.CreateManifest(3), screen =>
        {
            screen.Tap(390, 150);
            screen.Viewer.CurrentIndex.Should().Be(1);
            screen.Tap(200, 150);
            screen.Viewer.CurrentIndex.Should().Be(1);
            screen.Tap(10, 150);
            screen.Viewer.CurrentIndex.Should().Be(0);

            screen.Viewer.ZoomBy(3);
            screen.Tap(390, 150);
            screen.Viewer.CurrentIndex.Should().Be(0, "the user looks at a detail");
        });
    }

    [Fact]
    public Task Cancel_Should_ForgetAllFingers()
    {
        return RunAsync(FakeImages.CreateManifest(2), screen =>
        {
            screen.Viewer.ZoomBy(4);
            screen.Touch(SKTouchAction.Pressed, 150, 150, 0, 1);
            screen.Touch(SKTouchAction.Pressed, 250, 150, 10, 2);
            screen.Touch(SKTouchAction.Cancelled, 150, 150, 20, 1, inContact: false); // Android reports only one of them
            var before = screen.Viewer.Viewport;

            screen.Touch(SKTouchAction.Moved, 300, 150, 30, 2);
            screen.Viewer.Viewport.Should().Be(before);

            screen.Touch(SKTouchAction.Pressed, 200, 150, 40, 3);
            screen.Touch(SKTouchAction.Moved, 190, 150, 50, 3);
            screen.Viewer.Viewport.Scale.Should().Be(before.Scale, "there is only one finger now");
            screen.Viewer.Viewport.X.Should().BeApproximately(before.X + 10 / before.Scale, 1e-6);
        });
    }

    [Fact]
    public Task Drag_Should_GoOnAfterAPageTurn()
    {
        return RunAsync(FakeImages.CreateManifest(2), screen =>
        {
            screen.Touch(SKTouchAction.Pressed, 200, 150, 0);
            screen.Viewer.GoToNext();
            screen.Viewer.ZoomBy(4);
            var before = screen.Viewer.Viewport;

            screen.Touch(SKTouchAction.Moved, 190, 150, 500);

            screen.Viewer.Viewport.X.Should().BeApproximately(before.X + 10 / before.Scale, 1e-6);
        });
    }

    [Fact]
    public Task MouseWheel_Should_ZoomAtThePointer()
    {
        return RunAsync(FakeImages.CreateManifest(1), screen =>
        {
            screen.Viewer.ZoomBy(3);
            var before = screen.Viewer.Viewport;

            screen.Touch(SKTouchAction.WheelChanged, 150, 100, 0, device: SKTouchDeviceType.Mouse, inContact: false, wheel: 120);

            var after = screen.Viewer.Viewport;
            after.Scale.Should().BeApproximately(before.Scale * 1.25, 1e-9);
            after.ToContent(150, 100).X.Should().BeApproximately(before.ToContent(150, 100).X, 1e-6);
            after.ToContent(150, 100).Y.Should().BeApproximately(before.ToContent(150, 100).Y, 1e-6);
        });
    }

    [Fact]
    public Task MouseWithoutButton_Should_DoNothing()
    {
        return UiThread.RunAsync(async () =>
        {
            using var screen = await Screen.ShowAsync(new IiifManifestViewer { Connection = Screen.CreateConnection(new FakeImages()), Manifest = FakeImages.CreateManifest(1) });
            var e = new SKTouchEventArgs(1, SKTouchAction.Moved, SKMouseButton.Unknown, SKTouchDeviceType.Mouse, new SkiaSharp.SKPoint(5, 5), false);

            screen.Viewer.HandleTouch(e, TimeSpan.Zero);

            e.Handled.Should().BeFalse();
        });
    }

    [Fact]
    public Task Tap_Should_TellTheContentPoint_AndOnlyTurnThePageIfNotHandled()
    {
        return RunAsync(FakeImages.CreateManifest(3), screen =>
        {
            ContentTappedEventArgs? tapped = null;
            var handle = true;
            screen.Viewer.ContentTapped += (_, e) =>
            {
                tapped = e;
                e.Handled = handle;
            };

            screen.Tap(395, 150);
            tapped!.Point.Should().Be(screen.Viewer.Viewport.ToContent(395, 150));
            tapped.View.Canvases.Should().ContainSingle();
            screen.Viewer.CurrentIndex.Should().Be(0);

            handle = false;
            screen.Tap(395, 150);
            screen.Viewer.CurrentIndex.Should().Be(1);
        });
    }

    [Fact]
    public Task Click_Should_TellTheContentPoint_ButNotTurnThePage()
    {
        return RunAsync(FakeImages.CreateManifest(3), screen =>
        {
            var count = 0;
            screen.Viewer.ContentTapped += (_, _) => count++;

            screen.Touch(SKTouchAction.Pressed, 395, 150, 0, device: SKTouchDeviceType.Mouse);
            screen.Touch(SKTouchAction.Released, 395, 150, 80, device: SKTouchDeviceType.Mouse, inContact: false);
            count.Should().Be(1);
            screen.Viewer.CurrentIndex.Should().Be(0);

            screen.Swipe(300, 150, 100, 150, SKTouchDeviceType.Mouse);
            count.Should().Be(1, "dragging isn't a click");
            screen.Viewer.CurrentIndex.Should().Be(0);
        });
    }

    [Fact]
    public Task Highlights_Should_BeOutlined()
    {
        return RunAsync(FakeImages.CreateManifest(1), screen =>
        {
            var viewer = screen.Viewer;
            viewer.HighlightColor = Microsoft.Maui.Graphics.Colors.Black;
            viewer.Highlights = [new CanvasTarget(viewer.CurrentCanvas!.Id, null)];
            screen.Paint();

            // The left edge of the canvas, halfway down.
            var viewport = viewer.Viewport;
            var x = -viewport.X * viewport.Scale;
            screen.GetColor((x + 0.5) / 400, 0.5).Should().Be(SkiaSharp.SKColors.Black);
            screen.GetColor(0.5, 0.5).Should().Be(SkiaSharp.SKColors.Red);
        });
    }

    [Fact]
    public Task Overlay_Should_GetTheDrag_UntilASecondFingerZooms()
    {
        return RunAsync(FakeImages.CreateManifest(2), screen =>
        {
            var viewer = screen.Viewer;
            var selection = new RegionSelection { IsDrawing = true };
            viewer.Overlays.Add(selection);
            var taps = 0;
            viewer.ContentTapped += (_, _) => taps++;
            var before = viewer.Viewport;

            // The page is 300 pixels wide, and begins 50 pixels from the left.
            screen.Swipe(350, 30, 200, 60);

            selection.Selected.Should().Be(new CanvasTarget("https://example.org/canvas/0", new ContentRegion(500, 100, 500, 100)));
            viewer.Viewport.Should().Be(before);
            viewer.CurrentIndex.Should().Be(0, "a swipe would turn the page");

            screen.Touch(SKTouchAction.Pressed, 150, 150, 1000);
            screen.Touch(SKTouchAction.Moved, 180, 150, 1010);
            screen.Touch(SKTouchAction.Pressed, 220, 150, 1020, 1);
            screen.Touch(SKTouchAction.Moved, 260, 150, 1030, 1);
            viewer.Viewport.Scale.Should().BeApproximately(before.Scale * 2, 1e-6);
            screen.Touch(SKTouchAction.Released, 180, 150, 1040, inContact: false);
            screen.Touch(SKTouchAction.Released, 260, 150, 1050, 1, inContact: false);

            selection.Selected.Should().NotBeNull("zooming isn't drawing");
            screen.Tap(200, 150);
            selection.Selected.Should().BeNull();
            taps.Should().Be(0);
        });
    }

    [Fact]
    public Task Overlay_Should_LoseTheDrag_WhenThePageTurns()
    {
        return RunAsync(FakeImages.CreateManifest(2), screen =>
        {
            var selection = new RegionSelection { IsDrawing = true };
            screen.Viewer.Overlays.Add(selection);
            screen.Touch(SKTouchAction.Pressed, 100, 100, 0);

            screen.Viewer.GoToNext();
            var before = screen.Viewer.Viewport;
            screen.Touch(SKTouchAction.Moved, 200, 200, 10);
            screen.Touch(SKTouchAction.Released, 200, 200, 20, inContact: false);

            selection.Selected.Should().BeNull();
            screen.Viewer.Viewport.Should().Be(before);
        });
    }
}
