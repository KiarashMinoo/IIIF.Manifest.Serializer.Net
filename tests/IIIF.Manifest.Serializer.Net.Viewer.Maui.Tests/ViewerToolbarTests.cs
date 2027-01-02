using System;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Viewer.Tests;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Graphics;
using Xunit;
using Label = IIIF.Manifests.Serializer.Properties.Label;

namespace IIIF.Manifests.Serializer.Viewer.Maui.Tests;

public class ViewerToolbarTests
{
    private readonly FakeImages _images = new();

    private ViewerToolbar Create(Manifest? manifest)
    {
        return new ViewerToolbar { Viewer = new IiifManifestViewer { Connection = Screen.CreateConnection(_images), Manifest = manifest } };
    }

    private static Structure CreateRange(string name, int page)
    {
        return new Structure($"https://example.org/range/{name}", new Label(name)).AddCanvas($"https://example.org/canvas/{page}");
    }

    private static Manifest CreateBook()
    {
        return FakeImages.CreateManifest(4).AddStructure(CreateRange("one", 1).AddItem(CreateRange("one and a half", 2))).AddStructure(CreateRange("two", 3));
    }

    private static void Resize(ViewerToolbar toolbar, double width)
    {
        ((IView)toolbar).Measure(width, 800);
        ((IView)toolbar).Arrange(new Rect(0, 0, width, 800));
    }

    private static void Press(IconButton button)
    {
        if (button.Button.Command.CanExecute(null)) button.Button.Command.Execute(null);
    }

    [Fact]
    public Task Paging_Should_FollowTheViewer()
    {
        return UiThread.RunAsync(() =>
        {
            var toolbar = Create(null);
            toolbar.Page.Text.Should().BeEmpty();
            toolbar.Next.Button.IsEnabled.Should().BeFalse();
            toolbar.FitToView.Button.IsEnabled.Should().BeFalse();

            var viewer = toolbar.Viewer!;
            viewer.Manifest = FakeImages.CreateManifest(3);
            toolbar.Page.Text.Should().Be("1 / 3");
            toolbar.Previous.Button.IsEnabled.Should().BeFalse();
            toolbar.FitToView.Button.IsEnabled.Should().BeTrue();

            Press(toolbar.Next);
            viewer.CurrentIndex.Should().Be(1);
            toolbar.Page.Text.Should().Be("2 / 3");

            viewer.CurrentIndex = 2;
            toolbar.Page.Text.Should().Be("3 / 3");
            toolbar.Next.Button.IsEnabled.Should().BeFalse();

            Press(toolbar.Previous);
            toolbar.Page.Text.Should().Be("2 / 3");

            toolbar.Texts = new ViewerToolbarTexts { Page = "Seite {0} von {1}", Next = "Weiter" };
            toolbar.Page.Text.Should().Be("Seite 2 von 3");
            SemanticProperties.GetDescription(toolbar.Next.Button).Should().Be("Weiter");

            viewer.Manifest = null;
            toolbar.Page.Text.Should().BeEmpty();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Zoom_Should_ChangeTheView_AndFitItAgain()
    {
        return UiThread.RunAsync(async () =>
        {
            var toolbar = Create(FakeImages.CreateManifest(1));
            using var screen = await Screen.ShowAsync(toolbar.Viewer!);
            var fit = screen.Viewer.Viewport.Scale;

            Press(toolbar.ZoomIn);
            screen.Viewer.Viewport.Scale.Should().BeGreaterThan(fit);
            Press(toolbar.ZoomIn);
            var zoomed = screen.Viewer.Viewport.Scale;
            Press(toolbar.ZoomOut);
            screen.Viewer.Viewport.Scale.Should().BeLessThan(zoomed).And.BeGreaterThan(fit);
            Press(toolbar.FitToView);
            screen.Viewer.Viewport.Scale.Should().BeApproximately(fit, 1e-9);
        });
    }

    [Theory]
    [InlineData(360, false)]
    [InlineData(599, false)]
    [InlineData(600, true)]
    public Task Layout_Should_FloatInNarrowWindows_AndBeABarInWideOnes(double width, bool isWide)
    {
        return UiThread.RunAsync(() =>
        {
            var toolbar = Create(CreateBook());
            toolbar.IsContentsVisible = true;
            toolbar.Viewer!.MessageMargin = new Thickness(5);
            Resize(toolbar, isWide ? 360 : 1200);
            Resize(toolbar, width);

            Grid.GetRow(toolbar.Bar).Should().Be(isWide ? 0 : 1);
            toolbar.ZoomIn.IsVisible.Should().Be(isWide);
            toolbar.ZoomOut.IsVisible.Should().Be(isWide);
            toolbar.FitToView.IsVisible.Should().BeTrue();
            Grid.GetColumnSpan(toolbar.ContentsPanel).Should().Be(isWide ? 1 : 2);
            ((Grid)toolbar.Content).ColumnDefinitions[0].Width.Value.Should().Be(isWide ? 280 : 0);

            var messageMargin = toolbar.Viewer.MessageBar.Margin;
            messageMargin.Left.Should().Be(5);
            if (isWide) messageMargin.Bottom.Should().Be(5);
            else messageMargin.Bottom.Should().BeGreaterThan(50, "the bar floats above the messages");
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(400)]
    [InlineData(1200)]
    public Task Contents_Should_OpenEntries_AndCloseOnlyInNarrowWindows(double width)
    {
        return UiThread.RunAsync(() =>
        {
            var toolbar = Create(CreateBook());
            Resize(toolbar, width);
            toolbar.ContentsPanel.IsVisible.Should().BeFalse();
            SemanticProperties.GetDescription(toolbar.Contents.Button).Should().Be("Show contents");

            Press(toolbar.Contents);
            toolbar.IsContentsVisible.Should().BeTrue();
            toolbar.ContentsPanel.IsVisible.Should().BeTrue();
            toolbar.Contents.IsToggled.Should().BeTrue();
            SemanticProperties.GetDescription(toolbar.Contents.Button).Should().Be("Hide contents");

            var entries = toolbar.List.ItemsSource.Cast<ContentsItem>().ToList();
            entries.Select(x => (x.Text, x.Depth)).Should().Equal(("one", 0), ("one and a half", 1), ("two", 0));

            toolbar.List.SelectedItem = entries[1];
            toolbar.Viewer!.CurrentIndex.Should().Be(2);
            toolbar.IsContentsVisible.Should().Be(width >= 600);

            // Tapping the selected row again after turning the page.
            toolbar.Viewer.CurrentIndex = 0;
            toolbar.Open(entries[1]);
            toolbar.Viewer.CurrentIndex.Should().Be(2);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Contents_Should_BeHiddenWithoutRanges_AndFollowTheManifest()
    {
        return UiThread.RunAsync(() =>
        {
            var toolbar = Create(FakeImages.CreateManifest(2));
            toolbar.IsContentsVisible = true;
            toolbar.Contents.IsVisible.Should().BeFalse();
            toolbar.ContentsPanel.IsVisible.Should().BeFalse();

            toolbar.Viewer!.Manifest = CreateBook();
            toolbar.Contents.IsVisible.Should().BeTrue();
            toolbar.ContentsPanel.IsVisible.Should().BeTrue();

            toolbar.Viewer.Manifest!.AddStructure(CreateRange("three", 0));
            toolbar.Viewer.Refresh();
            toolbar.List.ItemsSource.Cast<ContentsItem>().Last().Text.Should().Be("three");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Paging_Should_PointToTheLeft_InARightToLeftBook()
    {
        return UiThread.RunAsync(() =>
        {
            var toolbar = Create(FakeImages.CreateManifest(3).SetViewingDirection(ViewingDirection.Rtl));
            Grid.GetColumn(toolbar.Next).Should().Be(0);
            Grid.GetColumn(toolbar.Previous).Should().Be(2);
            toolbar.Next.IsMirrored.Should().BeTrue();

            toolbar.Viewer!.Manifest = FakeImages.CreateManifest(3);
            Grid.GetColumn(toolbar.Next).Should().Be(2);
            toolbar.Next.IsMirrored.Should().BeFalse();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Viewer_Should_BeReplaceable()
    {
        return UiThread.RunAsync(() =>
        {
            var toolbar = Create(FakeImages.CreateManifest(3));
            var old = toolbar.Viewer!;
            toolbar.Viewer = new IiifManifestViewer { Manifest = FakeImages.CreateManifest(5) };
            toolbar.Page.Text.Should().Be("1 / 5");
            old.CurrentIndex = 2;
            toolbar.Page.Text.Should().Be("1 / 5");
            old.MessageBar.Margin.Bottom.Should().Be(0);
            ((Grid)toolbar.Content).Children.Should().HaveCount(3);

            toolbar.Viewer = null;
            toolbar.Bar.IsVisible.Should().BeFalse();
            return Task.CompletedTask;
        });
    }

    // Like the example in docs/Viewer/README.md.
    [Fact]
    public Task Xaml_Should_Work()
    {
        return UiThread.RunAsync(() =>
        {
            var page = new ContentPage().LoadFromXaml("""
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:iiif="clr-namespace:IIIF.Manifests.Serializer.Viewer.Maui;assembly=IIIF.Manifest.Serializer.Net.Viewer.Maui">
                    <iiif:ViewerToolbar IsContentsVisible="{Binding IsOpen}">
                        <iiif:IiifManifestViewer BackgroundColor="#202020" Manifest="{Binding Manifest}" />
                    </iiif:ViewerToolbar>
                </ContentPage>
                """);
            page.BindingContext = new Model { IsOpen = true, Manifest = CreateBook() };

            var toolbar = (ViewerToolbar)page.Content;
            toolbar.Page.Text.Should().Be("1 / 4");
            toolbar.ContentsPanel.IsVisible.Should().BeTrue();
            Press(toolbar.Contents);
            ((Model)page.BindingContext).IsOpen.Should().BeFalse();
            return Task.CompletedTask;
        });
    }

    private sealed class Model
    {
        public bool IsOpen { get; set; }

        public Manifest? Manifest { get; init; }
    }
}
