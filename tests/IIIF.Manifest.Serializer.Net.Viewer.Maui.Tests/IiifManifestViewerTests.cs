using System;
using System.ComponentModel;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Viewer.Tests;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using SkiaSharp;
using Xunit;
using Canvas = IIIF.Manifests.Serializer.Nodes.Canvas;
using Label = IIIF.Manifests.Serializer.Properties.Label;
using Manifest = IIIF.Manifests.Serializer.Nodes.Manifest;

namespace IIIF.Manifests.Serializer.Viewer.Maui.Tests;

public class IiifManifestViewerTests
{
    private readonly FakeImages _images = new();

    private IiifManifestViewer CreateViewer(Manifest? manifest = null)
    {
        return new IiifManifestViewer { Connection = Screen.CreateConnection(_images), Manifest = manifest };
    }

    [Fact]
    public Task Manifest_Should_DrawTheCurrentPage()
    {
        return UiThread.RunAsync(async () =>
        {
            using var screen = await Screen.ShowAsync(CreateViewer(FakeImages.CreateManifest(3)));

            screen.GetColor(0.5, 0.5).Should().Be(SKColors.Red);
            screen.Viewer.CurrentIndex.Should().Be(0);
            screen.Viewer.CanvasCount.Should().Be(3);

            screen.Viewer.CurrentIndex = 2;
            await screen.WaitUntilIdleAsync();

            screen.GetColor(0.5, 0.5).Should().Be(SKColors.Blue);
        });
    }

    [Fact]
    public Task Manifest_Should_DrawBothPagesOfASpread_AndNotMirrorThemInARightToLeftApplication()
    {
        return UiThread.RunAsync(async () =>
        {
            var viewer = CreateViewer(FakeImages.CreateManifest(3, "paged"));
            viewer.FlowDirection = FlowDirection.RightToLeft;
            viewer.CurrentIndex = 1;
            using var screen = await Screen.ShowAsync(viewer);

            viewer.Surface.FlowDirection.Should().Be(FlowDirection.LeftToRight);
            screen.GetColor(0.3, 0.5).Should().Be(SKColors.Lime);
            screen.GetColor(0.7, 0.5).Should().Be(SKColors.Blue);
        });
    }

    [Fact]
    public Task Bindings_Should_WorkInBothDirections()
    {
        return UiThread.RunAsync(async () =>
        {
            // The index is bound before the manifest arrives, as with a view model that loads it later.
            var model = new Model { Index = 1 };
            var viewer = CreateViewer();
            viewer.BindingContext = model;
            viewer.SetBinding(IiifManifestViewer.CurrentIndexProperty, nameof(Model.Index));
            viewer.SetBinding(IiifManifestViewer.CurrentCanvasProperty, nameof(Model.Canvas));
            viewer.SetBinding(IiifManifestViewer.ManifestProperty, nameof(Model.Manifest));
            using var screen = await Screen.ShowAsync(viewer);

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

            model.Index = 9;
            model.Index.Should().Be(0);
            viewer.CurrentIndex.Should().Be(0);

            model.Manifest = null;
            model.Index.Should().Be(-1);
            model.Canvas.Should().BeNull();
        });
    }

    // Like the example in docs/Viewer/README.md.
    [Fact]
    public Task Xaml_Should_ShowAManifestFromJson_AndBindToTheViewModel()
    {
        return UiThread.RunAsync(async () =>
        {
            var page = new ContentPage().LoadFromXaml("""
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:iiif="clr-namespace:IIIF.Manifests.Serializer.Viewer.Maui;assembly=IIIF.Manifest.Serializer.Net.Viewer.Maui">
                    <Grid RowDefinitions="*,Auto">
                        <iiif:IiifManifestViewer x:Name="Viewer" BackgroundColor="#202020" Manifest="{Binding Manifest}" CurrentIndex="{Binding Index}" />
                        <Button x:Name="Next" Grid.Row="1" Text="Next" Command="{Binding NextCommand, Source={x:Reference Viewer}}" />
                    </Grid>
                </ContentPage>
                """);
            var model = new Model();
            page.BindingContext = model;
            var viewer = page.FindByName<IiifManifestViewer>("Viewer");
            viewer.Connection = Screen.CreateConnection(_images);
            using var screen = await Screen.ShowAsync(viewer);

            model.Manifest = IiifSerializer.DeserializeManifest(IiifSerializer.Serialize(FakeImages.CreateManifest(3)));
            await screen.WaitUntilIdleAsync();
            screen.GetColor(0.5, 0.5).Should().Be(SKColors.Red);

            page.FindByName<Button>("Next").Command.Execute(null);
            model.Index.Should().Be(1);

            model.Index = 2;
            await screen.WaitUntilIdleAsync();
            screen.GetColor(0.5, 0.5).Should().Be(SKColors.Blue);
        });
    }

    [Fact]
    public Task CurrentIndex_Should_IgnoreValuesOutsideTheManifest()
    {
        return UiThread.RunAsync(() =>
        {
            var viewer = CreateViewer(FakeImages.CreateManifest(2));

            viewer.CurrentIndex = 5;
            viewer.CurrentIndex.Should().Be(0);

            viewer.CurrentCanvas = new Canvas("https://example.org/other", new Label("Other"), 10, 10);
            viewer.CurrentCanvas.Id.Should().Be("https://example.org/canvas/0");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task LayoutMode_Should_RearrangeAndKeepThePage()
    {
        return UiThread.RunAsync(async () =>
        {
            using var screen = await Screen.ShowAsync(CreateViewer(FakeImages.CreateManifest(4)));
            screen.Viewer.CurrentIndex = 2;

            screen.Viewer.LayoutMode = CanvasLayoutMode.Paged;
            await screen.WaitUntilIdleAsync();

            screen.Viewer.CurrentIndex.Should().Be(2);
            screen.GetColor(0.3, 0.5).Should().Be(SKColors.Lime);
            screen.GetColor(0.7, 0.5).Should().Be(SKColors.Blue);
        });
    }

    [Fact]
    public Task Commands_Should_BeUsableFromButtons()
    {
        return UiThread.RunAsync(async () =>
        {
            var viewer = CreateViewer();
            var next = new Button { Command = viewer.NextCommand };
            next.IsEnabled.Should().BeFalse("there is no manifest yet");
            viewer.ZoomInCommand.CanExecute(null).Should().BeFalse();

            viewer.Manifest = FakeImages.CreateManifest(2);
            using var screen = await Screen.ShowAsync(viewer);
            viewer.PreviousCommand.CanExecute(null).Should().BeFalse();
            next.IsEnabled.Should().BeTrue();
            next.SendClicked();
            viewer.CurrentIndex.Should().Be(1);
            next.IsEnabled.Should().BeFalse();

            var scale = viewer.Viewport.Scale;
            viewer.ZoomInCommand.Execute(null);
            viewer.Viewport.Scale.Should().BeApproximately(scale * 1.25, 1e-9);
            viewer.ZoomOutCommand.Execute(null);
            viewer.Viewport.Scale.Should().BeApproximately(scale, 1e-9);
        });
    }

    [Fact]
    public Task Scroll_Should_LoadOnlyWhatIsVisible_AndFollowTheUser()
    {
        return UiThread.RunAsync(async () =>
        {
            using var screen = await Screen.ShowAsync(CreateViewer(FakeImages.CreateManifest(50, "continuous")));
            var viewer = screen.Viewer;
            _images.GetRequestedPages().Should().OnlyContain(x => x < 4);

            viewer.GoToNext();
            viewer.CurrentIndex.Should().Be(1);
            viewer.Viewport.VisibleRegion.X.Should().BeInRange(0, 1000);

            viewer.CurrentIndex = 30;
            await screen.WaitUntilIdleAsync();
            screen.GetColor(0.5, 0.5).Should().Be(SKColors.Blue);
            _images.GetRequestedPages().Should().NotContain(15);

            for (var i = 0; i < 5; i++) screen.Swipe(390, 150, 10, 150);
            viewer.CurrentIndex.Should().BeGreaterThan(30, "the current canvas has left the view");
            await screen.WaitUntilIdleAsync();
            _images.GetRequestedPages().Should().Contain(viewer.CurrentIndex);
        });
    }

    [Fact]
    public Task GoTo_Should_ZoomToTheRegion_EvenBeforeTheViewerIsShown()
    {
        return UiThread.RunAsync(async () =>
        {
            var viewer = CreateViewer(FakeImages.CreateManifest(3));
            viewer.GoTo(new CanvasTarget("https://example.org/canvas/9", null)).Should().BeFalse();
            viewer.GoTo(new CanvasTarget("https://example.org/canvas/1", new ContentRegion(500, 500, 200, 200))).Should().BeTrue();
            using var screen = await Screen.ShowAsync(viewer);

            var region = viewer.Viewport.VisibleRegion;
            viewer.CurrentIndex.Should().Be(1);
            region.Height.Should().BeApproximately(200, 1e-6);
            (region.X + region.Width / 2).Should().BeApproximately(600, 1e-6);

            viewer.FitToView();
            viewer.Viewport.VisibleRegion.Height.Should().BeGreaterThanOrEqualTo(1000);
        });
    }

    [Fact]
    public Task Refresh_Should_KeepThePageAndTheZoom_WhenOtherCanvasesChange()
    {
        return UiThread.RunAsync(async () =>
        {
            var manifest = FakeImages.CreateManifest(3);
            var added = (Canvas)FakeImages.CreateManifest(4).Items.Last();
            using var screen = await Screen.ShowAsync(CreateViewer(manifest));
            var viewer = screen.Viewer;
            viewer.CurrentIndex = 1;
            viewer.ZoomBy(3);
            await screen.WaitUntilIdleAsync();
            var viewport = viewer.Viewport;
            var requests = _images.InfoRequests.Count;

            manifest.InsertItem(0, added);
            viewer.Refresh();
            screen.Paint();

            (viewer.CurrentIndex, viewer.CanvasCount).Should().Be((2, 4));
            viewer.Viewport.Should().Be(viewport);
            screen.GetColor(0.5, 0.5).Should().Be(SKColors.Lime, "the image doesn't disappear while it is loaded again");
            await screen.WaitUntilIdleAsync();
            _images.InfoRequests.Skip(requests).Should().NotContain("https://example.org/1/info.json");

            viewer.GoToPrevious();
            viewer.GoToPrevious();
            await screen.WaitUntilIdleAsync();
            screen.GetColor(0.5, 0.5).Should().Be(SKColors.Yellow);
        });
    }

    [Fact]
    public Task Refresh_Should_GoToTheNextPage_WhenTheCurrentOneIsRemoved()
    {
        return UiThread.RunAsync(async () =>
        {
            var manifest = FakeImages.CreateManifest(3);
            using var screen = await Screen.ShowAsync(CreateViewer(manifest));
            var viewer = screen.Viewer;
            viewer.CurrentIndex = 1;

            manifest.RemoveItem(manifest.Items.ElementAt(1));
            viewer.Refresh();
            await screen.WaitUntilIdleAsync();
            viewer.CurrentIndex.Should().Be(1);
            screen.GetColor(0.5, 0.5).Should().Be(SKColors.Blue);

            manifest.RemoveItem(manifest.Items.Last());
            viewer.Refresh();
            viewer.CurrentIndex.Should().Be(0);

            var last = manifest.Items.Single();
            manifest.RemoveItem(last);
            viewer.Refresh();
            screen.Paint();
            (viewer.CurrentIndex, viewer.CurrentCanvas).Should().Be((-1, null));

            manifest.AddItem(last);
            viewer.Refresh();
            await screen.WaitUntilIdleAsync();
            viewer.CurrentIndex.Should().Be(0);
            screen.GetColor(0.5, 0.5).Should().Be(SKColors.Red);
        });
    }

    [Fact]
    public Task Refresh_Should_ShowImagesThatAreAddedToTheCanvas_AndOtherwiseLoadNothing()
    {
        return UiThread.RunAsync(async () =>
        {
            var manifest = FakeImages.CreateManifest(1);
            var canvas = (Canvas)manifest.Items.Single();
            _images.Broken["https://example.org/0"] = true;
            using var screen = await Screen.ShowAsync(CreateViewer(manifest));
            var viewer = screen.Viewer;
            var requests = _images.InfoRequests.Count;

            canvas.SetLabel([new Label("new")]);
            viewer.Refresh();
            await screen.WaitUntilIdleAsync();
            _images.InfoRequests.Should().HaveCount(requests, "a failed image isn't tried again with every letter that is typed");
            viewer.LoadError.Should().NotBeNull();

            _images.Broken.Clear();
            viewer.LocalImages["https://example.org/local.png"] = FakeImages.Encode(SKColors.Blue);
            canvas.AddAnnotation(new Annotation("local", new ImageResource("https://example.org/local.png", ImageFormat.Png), canvas.Id + "#xywh=0,0,500,1000"));
            viewer.Refresh();
            await screen.WaitUntilIdleAsync();

            screen.GetColor(0.4, 0.5).Should().Be(SKColors.Blue);
            screen.GetColor(0.6, 0.5).Should().Be(SKColors.Red);
        });
    }

    [Fact]
    public Task FailedPage_Should_NotAffectTheOther_AndCanBeRetried()
    {
        return UiThread.RunAsync(async () =>
        {
            _images.Broken["https://example.org/1"] = true;
            var viewer = CreateViewer(FakeImages.CreateManifest(3, "paged"));
            viewer.CurrentIndex = 1;
            using var screen = await Screen.ShowAsync(viewer);

            viewer.LoadError.Should().BeOfType<HttpRequestException>();
            viewer.MessageBar.IsVisible.Should().BeTrue();
            screen.GetColor(0.7, 0.3).Should().Be(SKColors.Blue);

            viewer.ShowMessages = false;
            viewer.MessageBar.IsVisible.Should().BeFalse();
            viewer.ShowMessages = true;

            _images.Broken.Clear();
            viewer.MessageBar.RetryButton.SendClicked();
            await screen.WaitUntilIdleAsync();

            viewer.LoadError.Should().BeNull();
            viewer.MessageBar.IsVisible.Should().BeFalse();
            screen.GetColor(0.3, 0.5).Should().Be(SKColors.Lime);
        });
    }

    [Fact]
    public Task Detaching_Should_KeepThePosition()
    {
        return UiThread.RunAsync(async () =>
        {
            using var screen = await Screen.ShowAsync(CreateViewer(FakeImages.CreateManifest(3)));
            screen.Viewer.CurrentIndex = 1;
            screen.Viewer.ZoomBy(3);
            await screen.WaitUntilIdleAsync();
            var viewport = screen.Viewer.Viewport;

            screen.Viewer.Detach();
            screen.Viewer.Attach();
            await screen.WaitUntilIdleAsync();

            screen.Viewer.Viewport.Should().Be(viewport);
            screen.GetColor(0.5, 0.5).Should().Be(SKColors.Lime);
        });
    }

    [Fact]
    public Task Viewer_Should_BeCollectedAfterDetaching()
    {
        return UiThread.RunAsync(async () =>
        {
            var connection = Screen.CreateConnection(_images);
            var reference = await ShowAndDetachAsync(connection);

            for (var i = 0; i < 20 && reference.IsAlive; i++)
            {
                await Task.Delay(50);
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            reference.IsAlive.Should().BeFalse();
            GC.KeepAlive(connection);
        });

        static async Task<WeakReference> ShowAndDetachAsync(ViewerConnection connection)
        {
            using var screen = await Screen.ShowAsync(new IiifManifestViewer { Connection = connection, Manifest = FakeImages.CreateManifest(1) });
            return new WeakReference(screen.Viewer);
        }
    }

    [Fact]
    public void Assembly_Should_OnlyBeReferencedByApplications()
    {
        new[] { typeof(Manifest), typeof(CanvasNavigator), typeof(Skia.ImageRenderer) }
            .SelectMany(x => x.Assembly.GetReferencedAssemblies())
            .Should().NotContain(x => x.Name!.Contains("Maui"));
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

    [Fact]
    public Task Overlays_Should_BeDrawnAboveTheImages()
    {
        return UiThread.RunAsync(async () =>
        {
            var manifest = FakeImages.CreateManifest(1);
            manifest.Items.OfType<Canvas>().Single().SetPhysicalDimensions(0.5, PhysicalUnit.Millimeter);
            var viewer = CreateViewer(manifest);
            using var screen = await Screen.ShowAsync(viewer);
            screen.GetColor(0.5, 0.5).Should().Be(SKColors.Red);

            var scaleBar = new ScaleBar { Margin = 130, Color = SKColors.Blue };
            viewer.Overlays.Add(scaleBar);
            screen.Paint();

            // The bottom line of the bar is 130 + 8 pixels above the edge of the screen, which is 300 pixels high.
            screen.GetColor(0.5, 161.0 / 300).Should().Be(SKColors.Blue);

            viewer.Overlays.Clear();
            screen.Paint();
            screen.GetColor(0.5, 161.0 / 300).Should().Be(SKColors.Red);
        });
    }
}
