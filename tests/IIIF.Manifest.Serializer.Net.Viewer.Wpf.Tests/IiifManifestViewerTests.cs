using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Viewer.Tests;
using SkiaSharp;
using Xunit;
using Canvas = IIIF.Manifests.Serializer.Nodes.Canvas;
using ImageFormat = IIIF.Manifests.Serializer.Properties.ImageFormat;
using Label = IIIF.Manifests.Serializer.Properties.Label;

namespace IIIF.Manifests.Serializer.Viewer.Wpf.Tests;

public class IiifManifestViewerTests
{
    private readonly FakeImages _images = new();

    private IiifManifestViewer CreateViewer(Manifest? manifest = null)
    {
        return new IiifManifestViewer { Connection = CreateConnection(), Manifest = manifest };
    }

    private ViewerConnection CreateConnection()
    {
        return new ViewerConnection(new CanvasImageLoader(new TileSourceResolver(_images)), _images);
    }

    [Fact]
    public Task Manifest_Should_DrawTheCurrentPage()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var window = await ViewerWindow.ShowAsync(CreateViewer(FakeImages.CreateManifest(3)));

            window.GetColor(0.5, 0.5).Should().Be(Colors.Red);
            window.Viewer.CurrentIndex.Should().Be(0);
            window.Viewer.CanvasCount.Should().Be(3);

            window.Viewer.CurrentIndex = 2;
            await window.WaitUntilIdleAsync();

            window.GetColor(0.5, 0.5).Should().Be(Colors.Blue);
        });
    }

    [Fact]
    public Task Manifest_Should_DrawBothPagesOfASpread_AndNotMirrorThemInARightToLeftApplication()
    {
        return WpfThread.RunAsync(async () =>
        {
            var viewer = CreateViewer(FakeImages.CreateManifest(3, "paged"));
            viewer.FlowDirection = FlowDirection.RightToLeft;
            viewer.CurrentIndex = 1;
            using var window = await ViewerWindow.ShowAsync(viewer);

            window.GetColor(0.3, 0.5).Should().Be(Colors.Lime);
            window.GetColor(0.7, 0.5).Should().Be(Colors.Blue);
        });
    }

    [Fact]
    public Task Bindings_Should_WorkInBothDirections()
    {
        return WpfThread.RunAsync(async () =>
        {
            // The index is bound before the manifest arrives, as with a view model that loads it later.
            var model = new Model { Index = 1 };
            var viewer = CreateViewer();
            viewer.DataContext = model;
            viewer.SetBinding(IiifManifestViewer.CurrentIndexProperty, nameof(Model.Index));
            viewer.SetBinding(IiifManifestViewer.CurrentCanvasProperty, nameof(Model.Canvas));
            viewer.SetBinding(IiifManifestViewer.ManifestProperty, nameof(Model.Manifest));
            using var window = await ShowWithoutManifestAsync(viewer);

            model.Manifest = FakeImages.CreateManifest(4);
            model.Index.Should().Be(1);
            model.Canvas.Should().BeSameAs(model.Manifest.Items.ElementAt(1));

            viewer.GoToNext();
            model.Index.Should().Be(2);
            model.Canvas.Should().BeSameAs(model.Manifest.Items.ElementAt(2));

            model.Canvas = (Canvas)model.Manifest.Items.ElementAt(3);
            model.Index.Should().Be(3);

            model.Index = 0;
            model.Canvas.Should().BeSameAs(model.Manifest.Items.First());

            model.Index = 2;
            model.Manifest = FakeImages.CreateManifest(4);
            model.Index.Should().Be(0, "another manifest starts at its own beginning");

            model.Manifest = null;
            model.Index.Should().Be(-1);
            model.Canvas.Should().BeNull();
        });
    }

    [Fact]
    public Task Xaml_Should_ShowAManifestFromJson_AndBindToTheViewModel()
    {
        return WpfThread.RunAsync(async () =>
        {
            var content = (DockPanel)XamlReader.Parse("""
                <DockPanel xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                           xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                           xmlns:iiif="clr-namespace:IIIF.Manifests.Serializer.Viewer.Wpf;assembly=IIIF.Manifest.Serializer.Net.Viewer.Wpf">
                    <Button x:Name="Next" DockPanel.Dock="Bottom" Content="Next" Command="NavigationCommands.NextPage"
                            CommandTarget="{Binding ElementName=Viewer}" />
                    <iiif:IiifManifestViewer x:Name="Viewer" Background="#202020" Manifest="{Binding Manifest}" CurrentIndex="{Binding Index}" />
                </DockPanel>
                """);
            var model = new Model();
            content.DataContext = model;
            var viewer = (IiifManifestViewer)content.FindName("Viewer");
            viewer.Connection = CreateConnection();
            using var window = await ViewerWindow.ShowAsync(viewer, content);

            model.Manifest = IiifSerializer.DeserializeManifest(IiifSerializer.Serialize(FakeImages.CreateManifest(3)));
            await window.WaitUntilIdleAsync();
            window.GetColor(0.5, 0.4).Should().Be(Colors.Red);

            var next = (Button)content.FindName("Next");
            ((RoutedCommand)next.Command).Execute(next.CommandParameter, next.CommandTarget);
            model.Index.Should().Be(1);

            model.Index = 2;
            await window.WaitUntilIdleAsync();
            window.GetColor(0.5, 0.4).Should().Be(Colors.Blue);
        });
    }

    [Fact]
    public Task CurrentIndex_Should_IgnoreValuesOutsideTheManifest()
    {
        return WpfThread.RunAsync(() =>
        {
            var viewer = CreateViewer(FakeImages.CreateManifest(2));

            viewer.CurrentIndex = 5;
            viewer.CurrentIndex.Should().Be(0);

            viewer.CurrentCanvas = new Canvas("https://example.org/other", new Properties.Label("Other"), 10, 10);
            viewer.CurrentCanvas.Id.Should().Be("https://example.org/canvas/0");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task LayoutMode_Should_RearrangeAndKeepThePage()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var window = await ViewerWindow.ShowAsync(CreateViewer(FakeImages.CreateManifest(4)));
            window.Viewer.CurrentIndex = 2;

            window.Viewer.LayoutMode = CanvasLayoutMode.Paged;
            await window.WaitUntilIdleAsync();

            window.Viewer.CurrentIndex.Should().Be(2);
            window.GetColor(0.3, 0.5).Should().Be(Colors.Lime);
            window.GetColor(0.7, 0.5).Should().Be(Colors.Blue);
        });
    }

    [Fact]
    public Task Keys_Should_TurnPagesZoomAndPan()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var window = await ViewerWindow.ShowAsync(CreateViewer(FakeImages.CreateManifest(3)));
            var viewer = window.Viewer;

            window.Press(Key.PageDown);
            window.Press(Key.PageDown);
            window.Press(Key.PageDown);
            viewer.CurrentIndex.Should().Be(2);
            window.Press(Key.PageUp);
            viewer.CurrentIndex.Should().Be(1);

            var fitted = viewer.Viewport.Scale;
            for (var i = 0; i < 5; i++) window.Press(Key.OemPlus);
            viewer.Viewport.Scale.Should().BeApproximately(fitted * Math.Pow(1.25, 5), 1e-9);

            var before = viewer.Viewport;
            window.Press(Key.Right);
            window.Press(Key.Down);
            viewer.Viewport.X.Should().BeApproximately(before.X + 80 * window.Dpi / before.Scale, 1e-9, "the right arrow shows what is further right");
            viewer.Viewport.Y.Should().BeApproximately(before.Y + 80 * window.Dpi / before.Scale, 1e-9);

            window.Press(Key.D0);
            viewer.Viewport.Scale.Should().BeApproximately(fitted, 1e-9);
        });
    }

    [Fact]
    public Task Commands_Should_BeUsableFromButtons()
    {
        return WpfThread.RunAsync(() =>
        {
            var viewer = CreateViewer(FakeImages.CreateManifest(2));

            NavigationCommands.PreviousPage.CanExecute(null, viewer).Should().BeFalse();
            NavigationCommands.NextPage.CanExecute(null, viewer).Should().BeTrue();
            NavigationCommands.NextPage.Execute(null, viewer);
            viewer.CurrentIndex.Should().Be(1);
            NavigationCommands.NextPage.CanExecute(null, viewer).Should().BeFalse();
            return Task.CompletedTask;
        });
    }

    // Input events take the position from the mouse itself, so these tests call what the event handlers call.
    [Fact]
    public Task MouseWheel_Should_ZoomAtThePointer()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var window = await ViewerWindow.ShowAsync(CreateViewer(FakeImages.CreateManifest(1)));
            window.Viewer.ZoomBy(3);
            var before = window.Viewer.Viewport;
            var pointer = new Point(150, 100);

            window.Viewer.Zoom(Mouse.MouseWheelDeltaForOneLine, pointer);

            var after = window.Viewer.Viewport;
            after.Scale.Should().BeApproximately(before.Scale * 1.25, 1e-9);
            var (expected, actual) = (before.ToContent(150 * window.Dpi, 100 * window.Dpi), after.ToContent(150 * window.Dpi, 100 * window.Dpi));
            actual.X.Should().BeApproximately(expected.X, 1e-6);
            actual.Y.Should().BeApproximately(expected.Y, 1e-6);
        });
    }

    [Fact]
    public Task Dragging_Should_MoveTheImageWithThePointer_AndCoast()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var window = await ViewerWindow.ShowAsync(CreateViewer(FakeImages.CreateManifest(2)));
            var viewer = window.Viewer;
            viewer.ZoomBy(8);
            var before = viewer.Viewport;

            viewer.BeginDrag(new Point(200, 150), TimeSpan.Zero);
            viewer.Drag(new Point(170, 140), TimeSpan.FromMilliseconds(30));

            var after = viewer.Viewport;
            after.X.Should().BeApproximately(before.X + 30 * window.Dpi / before.Scale, 1e-6);
            after.Y.Should().BeApproximately(before.Y + 10 * window.Dpi / before.Scale, 1e-6);

            viewer.EndDrag(TimeSpan.FromMilliseconds(31));
            await WpfThread.WaitUntilAsync(() => viewer.Viewport.X > after.X + 5, "the image moves on");
        });
    }

    [Fact]
    public Task MouseEvents_Should_ReachTheViewer()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var window = await ViewerWindow.ShowAsync(CreateViewer(FakeImages.CreateManifest(1)));
            var surface = (UIElement)window.Viewer.FindName("Surface");
            var scale = window.Viewer.Viewport.Scale;

            var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, Mouse.MouseWheelDeltaForOneLine) { RoutedEvent = UIElement.MouseWheelEvent };
            surface.RaiseEvent(wheel);

            wheel.Handled.Should().BeTrue("a surrounding ScrollViewer would scroll otherwise");
            window.Viewer.Viewport.Scale.Should().BeApproximately(scale * 1.25, 1e-9);

            surface.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            surface.IsMouseCaptured.Should().BeTrue();
            window.Viewer.IsFocused.Should().BeTrue("the keys work after a click");

            surface.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 1, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
            surface.IsMouseCaptured.Should().BeFalse();
        });
    }

    [Fact]
    public Task Dragging_Should_GoOnAfterAPageTurn()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var window = await ViewerWindow.ShowAsync(CreateViewer(FakeImages.CreateManifest(2)));
            window.Viewer.BeginDrag(new Point(200, 150), TimeSpan.Zero);

            window.Press(Key.PageDown);
            window.Viewer.ZoomBy(4);
            var before = window.Viewer.Viewport;
            window.Viewer.Drag(new Point(190, 150), TimeSpan.FromMilliseconds(500));

            window.Viewer.Viewport.X.Should().BeApproximately(before.X + 10 * window.Dpi / before.Scale, 1e-6);
        });
    }

    [Fact]
    public Task Scroll_Should_LoadOnlyWhatIsVisible_AndFollowTheUser()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var window = await ViewerWindow.ShowAsync(CreateViewer(FakeImages.CreateManifest(50, "continuous")));
            var viewer = window.Viewer;
            _images.GetRequestedPages().Should().OnlyContain(x => x < 4);

            window.Press(Key.PageDown);
            viewer.CurrentIndex.Should().Be(1);
            viewer.Viewport.VisibleRegion.X.Should().BeInRange(0, 1000);

            viewer.CurrentIndex = 30;
            await window.WaitUntilIdleAsync();
            window.GetColor(0.5, 0.5).Should().Be(Colors.Blue);
            _images.GetRequestedPages().Should().NotContain(15);

            for (var i = 0; i < 20; i++) window.Press(Key.Right);
            viewer.CurrentIndex.Should().BeGreaterThan(30, "the current canvas has left the view");
            await window.WaitUntilIdleAsync();
            _images.GetRequestedPages().Should().Contain(viewer.CurrentIndex);
        });
    }

    [Fact]
    public Task GoTo_Should_ZoomToTheRegion_EvenBeforeTheViewerIsShown()
    {
        return WpfThread.RunAsync(async () =>
        {
            var viewer = CreateViewer(FakeImages.CreateManifest(3));
            viewer.GoTo(new CanvasTarget("https://example.org/canvas/9", null)).Should().BeFalse();
            viewer.GoTo(new CanvasTarget("https://example.org/canvas/1", new ContentRegion(500, 500, 200, 200))).Should().BeTrue();
            using var window = await ViewerWindow.ShowAsync(viewer);

            var region = viewer.Viewport.VisibleRegion;
            viewer.CurrentIndex.Should().Be(1);
            region.Height.Should().BeApproximately(200, 1e-6);
            (region.X + region.Width / 2).Should().BeApproximately(600, 1e-6);
        });
    }

    [Fact]
    public Task Refresh_Should_KeepThePageAndTheZoom_WhenOtherCanvasesChange()
    {
        return WpfThread.RunAsync(async () =>
        {
            var manifest = FakeImages.CreateManifest(3);
            var added = (Canvas)FakeImages.CreateManifest(4).Items.Last();
            using var window = await ViewerWindow.ShowAsync(CreateViewer(manifest));
            var viewer = window.Viewer;
            viewer.CurrentIndex = 1;
            viewer.ZoomBy(3);
            await window.WaitUntilIdleAsync();
            var viewport = viewer.Viewport;
            var requests = _images.InfoRequests.Count;

            manifest.InsertItem(0, added);
            viewer.Refresh();
            await window.WaitUntilIdleAsync();

            (viewer.CurrentIndex, viewer.CanvasCount).Should().Be((2, 4));
            viewer.Viewport.Should().Be(viewport);
            window.GetColor(0.5, 0.5).Should().Be(Colors.Lime);
            _images.InfoRequests.Skip(requests).Should().NotContain("https://example.org/1/info.json");

            viewer.GoToPrevious();
            viewer.GoToPrevious();
            await window.WaitUntilIdleAsync();
            window.GetColor(0.5, 0.5).Should().Be(Colors.Yellow);
        });
    }

    [Fact]
    public Task Refresh_Should_GoToTheNextPage_WhenTheCurrentOneIsRemoved()
    {
        return WpfThread.RunAsync(async () =>
        {
            var manifest = FakeImages.CreateManifest(3);
            using var window = await ViewerWindow.ShowAsync(CreateViewer(manifest));
            var viewer = window.Viewer;
            viewer.CurrentIndex = 1;

            manifest.RemoveItem(manifest.Items.ElementAt(1));
            viewer.Refresh();
            await window.WaitUntilIdleAsync();
            viewer.CurrentIndex.Should().Be(1);
            window.GetColor(0.5, 0.5).Should().Be(Colors.Blue);

            manifest.RemoveItem(manifest.Items.Last());
            viewer.Refresh();
            viewer.CurrentIndex.Should().Be(0);

            var last = manifest.Items.Single();
            manifest.RemoveItem(last);
            viewer.Refresh();
            await window.WaitUntilIdleAsync();
            (viewer.CurrentIndex, viewer.CurrentCanvas).Should().Be((-1, null));

            manifest.AddItem(last);
            viewer.Refresh();
            await window.WaitUntilIdleAsync();
            viewer.CurrentIndex.Should().Be(0);
            window.GetColor(0.5, 0.5).Should().Be(Colors.Red);
        });
    }

    [Fact]
    public Task Refresh_Should_ShowImagesThatAreAddedToTheCanvas_AndOtherwiseLoadNothing()
    {
        return WpfThread.RunAsync(async () =>
        {
            var manifest = FakeImages.CreateManifest(1);
            var canvas = (Canvas)manifest.Items.Single();
            _images.Broken["https://example.org/0"] = true;
            using var window = await ViewerWindow.ShowAsync(CreateViewer(manifest));
            var viewer = window.Viewer;
            var requests = _images.InfoRequests.Count;

            canvas.SetLabel([new Label("new")]);
            viewer.Refresh();
            await window.WaitUntilIdleAsync();
            _images.InfoRequests.Should().HaveCount(requests, "a failed image isn't tried again with every letter that is typed");
            viewer.LoadError.Should().NotBeNull();

            _images.Broken.Clear();
            viewer.LocalImages["https://example.org/local.png"] = FakeImages.Encode(SKColors.Blue);
            canvas.AddAnnotation(new Annotation("local", new ImageResource("https://example.org/local.png", ImageFormat.Png), canvas.Id + "#xywh=0,0,500,1000"));
            viewer.Refresh();
            await window.WaitUntilIdleAsync();

            window.GetColor(0.4, 0.5).Should().Be(Colors.Blue);
            window.GetColor(0.6, 0.5).Should().Be(Colors.Red);
        });
    }

    [Fact]
    public Task Click_Should_ReportThePlace_UnlessThePointerMovesOrTheContentGlides()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var window = await ViewerWindow.ShowAsync(CreateViewer(FakeImages.CreateManifest(2)));
            var viewer = window.Viewer;
            var clicks = new List<ContentClickedEventArgs>();
            viewer.ContentClicked += (_, e) => clicks.Add(e);
            var before = viewer.Viewport;

            viewer.BeginDrag(new Point(200, 150), TimeSpan.Zero);
            viewer.Drag(new Point(202, 151), TimeSpan.FromMilliseconds(30));
            viewer.EndDrag(TimeSpan.FromMilliseconds(60));

            viewer.Viewport.Should().Be(before, "a click doesn't move the image");
            var click = clicks.Should().ContainSingle().Subject;
            click.Point.X.Should().BeApproximately(500, 5);
            click.Point.Y.Should().BeApproximately(500, 5);
            click.Scale.Should().BeApproximately(before.Scale / window.Dpi, 1e-9);
            click.View.Canvases.Single().Canvas.Should().BeSameAs(viewer.CurrentCanvas);

            viewer.ZoomBy(8);
            viewer.BeginDrag(new Point(200, 150), TimeSpan.Zero);
            viewer.Drag(new Point(170, 140), TimeSpan.FromMilliseconds(30));
            viewer.Drag(new Point(200, 150), TimeSpan.FromMilliseconds(60));
            viewer.Drag(new Point(170, 140), TimeSpan.FromMilliseconds(90));
            viewer.EndDrag(TimeSpan.FromMilliseconds(91));
            clicks.Should().HaveCount(1, "that was a drag");

            viewer.BeginDrag(new Point(200, 150), TimeSpan.FromMilliseconds(100));
            viewer.EndDrag(TimeSpan.FromMilliseconds(110));
            clicks.Should().HaveCount(1, "the click has only stopped the image");
        });
    }

    [Fact]
    public Task Overlay_Should_GetTheDrag_InsteadOfTheImage()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var window = await ViewerWindow.ShowAsync(CreateViewer(FakeImages.CreateManifest(2)));
            var viewer = window.Viewer;
            viewer.ZoomBy(2);
            var selection = new RegionSelection { IsDrawing = true };
            viewer.Overlays.Add(selection);
            var clicks = 0;
            viewer.ContentClicked += (_, _) => clicks++;
            var before = viewer.Viewport;

            viewer.BeginDrag(new Point(200, 150), TimeSpan.Zero);
            viewer.Drag(new Point(260, 210), TimeSpan.FromMilliseconds(30));
            viewer.EndDrag(TimeSpan.FromMilliseconds(31));

            // The center of the page is the center of the window, and a unit has 0.6 WPF units.
            viewer.Viewport.Should().Be(before);
            selection.Selected!.CanvasId.Should().Be("https://example.org/canvas/0");
            var region = selection.Selected.Region!.Value;
            region.X.Should().BeApproximately(500, 1);
            region.Y.Should().BeApproximately(500, 1);
            region.Width.Should().BeApproximately(100, 2);
            region.Height.Should().BeApproximately(100, 2);
            await window.WaitUntilIdleAsync();
            window.GetColor(0.25, 0.5).Should().NotBe(Colors.Red, "the rest is darker");
            window.GetColor(0.55, 0.57).Should().Be(Colors.Red);

            viewer.BeginDrag(new Point(100, 100), TimeSpan.Zero);
            window.Press(Key.PageDown);
            viewer.Drag(new Point(200, 200), TimeSpan.FromMilliseconds(30));
            viewer.EndDrag(TimeSpan.FromMilliseconds(31));
            selection.Selected.CanvasId.Should().Be("https://example.org/canvas/0", "turning the page ends the drag");

            viewer.BeginDrag(new Point(100, 100), TimeSpan.Zero);
            viewer.EndDrag(TimeSpan.FromMilliseconds(31));
            selection.Selected.Should().BeNull();
            clicks.Should().Be(0);

            selection.IsDrawing = false;
            viewer.BeginDrag(new Point(100, 100), TimeSpan.Zero);
            viewer.EndDrag(TimeSpan.FromMilliseconds(31));
            clicks.Should().Be(1);
        });
    }

    [Fact]
    public Task Overlay_Should_GetTheReleaseOfTheMouse()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var window = await ViewerWindow.ShowAsync(CreateViewer(FakeImages.CreateManifest(1)));
            var viewer = window.Viewer;
            var selection = new RegionSelection { IsDrawing = true };
            viewer.Overlays.Add(selection);
            var wasCaptured = true;
            selection.SelectedChanged += (_, _) => wasCaptured = viewer.Surface.IsMouseCaptured;
            viewer.Surface.CaptureMouse();
            viewer.BeginDrag(new Point(150, 150), TimeSpan.Zero);
            viewer.Drag(new Point(250, 250), TimeSpan.FromMilliseconds(30));

            viewer.EndDrag(TimeSpan.FromMilliseconds(31));

            selection.Selected.Should().NotBeNull("releasing the mouse doesn't cancel the drag");
            wasCaptured.Should().BeFalse("a handler may open a dialog");
        });
    }

    [Fact]
    public Task Highlights_Should_BeOutlined()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var window = await ViewerWindow.ShowAsync(CreateViewer(FakeImages.CreateManifest(1)));
            window.Viewer.HighlightColor = Colors.Blue;

            // The left edge goes through the middle of the window.
            window.Viewer.Highlights = [new CanvasTarget("https://example.org/canvas/0", new ContentRegion(500, 300, 300, 400)), new CanvasTarget("other", null)];
            await window.WaitUntilIdleAsync();

            window.GetColor(0.5, 0.5).Should().Be(Colors.Blue);
            window.GetColor(0.55, 0.5).Should().Be(Colors.Red);

            window.Viewer.Highlights = [];
            await window.WaitUntilIdleAsync();
            window.GetColor(0.5, 0.5).Should().Be(Colors.Red);
        });
    }

    [Fact]
    public Task FailedPage_Should_NotAffectTheOther_AndCanBeRetried()
    {
        return WpfThread.RunAsync(async () =>
        {
            _images.Broken["https://example.org/1"] = true;
            var viewer = CreateViewer(FakeImages.CreateManifest(3, "paged"));
            viewer.CurrentIndex = 1;
            using var window = await ViewerWindow.ShowAsync(viewer);

            viewer.LoadError.Should().BeOfType<HttpRequestException>();
            IsVisible(viewer, "MessageBar").Should().BeTrue();
            window.GetColor(0.7, 0.3).Should().Be(Colors.Blue);

            _images.Broken.Clear();
            ((Button)viewer.FindName("RetryButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await window.WaitUntilIdleAsync();

            viewer.LoadError.Should().BeNull();
            IsVisible(viewer, "MessageBar").Should().BeFalse();
            window.GetColor(0.3, 0.5).Should().Be(Colors.Lime);
        });
    }

    [Fact]
    public Task Unloading_Should_KeepThePosition()
    {
        return WpfThread.RunAsync(async () =>
        {
            using var window = await ViewerWindow.ShowAsync(CreateViewer(FakeImages.CreateManifest(3)));
            window.Viewer.CurrentIndex = 1;
            window.Viewer.ZoomBy(3);
            await window.WaitUntilIdleAsync();
            var viewport = window.Viewer.Viewport;

            window.SetContent(null);
            await WpfThread.WaitUntilAsync(() => !window.Viewer.IsLoaded, "the viewer is unloaded");
            window.SetContent(window.Viewer);
            await window.WaitUntilIdleAsync();

            window.Viewer.Viewport.Should().Be(viewport);
            window.GetColor(0.5, 0.5).Should().Be(Colors.Lime);
        });
    }

    [Fact]
    public Task Viewer_Should_BeCollectedAfterItsWindowIsClosed()
    {
        return WpfThread.RunAsync(async () =>
        {
            var connection = CreateConnection();
            var reference = await ShowAndCloseAsync(connection);

            for (var i = 0; i < 20 && reference.IsAlive; i++)
            {
                await Task.Delay(50);
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            reference.IsAlive.Should().BeFalse();
            GC.KeepAlive(connection);
        });

        static async Task<WeakReference> ShowAndCloseAsync(ViewerConnection connection)
        {
            using var window = await ViewerWindow.ShowAsync(new IiifManifestViewer { Connection = connection, Manifest = FakeImages.CreateManifest(1) });
            return new WeakReference(window.Viewer);
        }
    }

    [Fact]
    public void Assembly_Should_OnlyBeReferencedByApplications()
    {
        new[] { typeof(Manifest), typeof(CanvasNavigator), typeof(Skia.ImageRenderer) }
            .SelectMany(x => x.Assembly.GetReferencedAssemblies())
            .Should().NotContain(x => x.Name!.EndsWith("Viewer.Wpf") || x.Name == "PresentationFramework" || x.Name!.StartsWith("Microsoft.Web.WebView2"));
    }

    private static bool IsVisible(IiifManifestViewer viewer, string name)
    {
        return ((UIElement)viewer.FindName(name)).Visibility == Visibility.Visible;
    }

    private static async Task<IDisposable> ShowWithoutManifestAsync(IiifManifestViewer viewer)
    {
        return await ViewerWindow.ShowAsync(viewer);
    }

    private sealed class Model : INotifyPropertyChanged
    {
        private int _index;
        private Canvas? _canvas;
        private Manifest? _manifest;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Index
        {
            get => _index;
            set
            {
                _index = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Index)));
            }
        }

        public Canvas? Canvas
        {
            get => _canvas;
            set
            {
                _canvas = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Canvas)));
            }
        }

        public Manifest? Manifest
        {
            get => _manifest;
            set
            {
                _manifest = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Manifest)));
            }
        }
    }
}
