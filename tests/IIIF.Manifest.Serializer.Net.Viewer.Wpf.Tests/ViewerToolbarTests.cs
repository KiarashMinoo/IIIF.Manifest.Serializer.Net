using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Viewer.Tests;
using Xunit;
using Label = IIIF.Manifests.Serializer.Properties.Label;

namespace IIIF.Manifests.Serializer.Viewer.Wpf.Tests;

public class ViewerToolbarTests
{
    private readonly FakeImages _images = new();

    private ViewerToolbar Create(Manifest manifest)
    {
        return new ViewerToolbar { Content = CreateViewer(manifest) };
    }

    private IiifManifestViewer CreateViewer(Manifest manifest)
    {
        return new IiifManifestViewer { Connection = new ViewerConnection(new CanvasImageLoader(new TileSourceResolver(_images)), _images), Manifest = manifest };
    }

    private static Task<ViewerWindow> ShowAsync(ViewerToolbar toolbar)
    {
        return ViewerWindow.ShowAsync((IiifManifestViewer)toolbar.Content, toolbar, 800, 500);
    }

    private static Structure CreateRange(string name, int page)
    {
        return new Structure($"https://example.org/range/{name}", new Label(name)).AddCanvas($"https://example.org/canvas/{page}");
    }

    private static Manifest CreateBook()
    {
        return FakeImages.CreateManifest(4).AddStructure(CreateRange("one", 1).AddItem(CreateRange("one and a half", 2))).AddStructure(CreateRange("two", 3));
    }

    private static T Get<T>(ViewerToolbar toolbar, string name) where T : class
    {
        return (T)toolbar.Template.FindName(name, toolbar);
    }

    private static bool Press(ViewerToolbar toolbar, string name)
    {
        var button = Get<Button>(toolbar, name);
        var command = (RoutedCommand)button.Command;
        if (!command.CanExecute(null, button.CommandTarget)) return false;

        command.Execute(null, button.CommandTarget);
        return true;
    }

    private static IEnumerable<T> Find<T>(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var other in Find<T>(child)) yield return other;
        }
    }

    [Fact]
    public Task Paging_Should_FollowTheViewer()
    {
        return WpfThread.RunAsync(async () =>
        {
            var toolbar = Create(FakeImages.CreateManifest(3));
            using var window = await ShowAsync(toolbar);
            var page = Get<ContentControl>(toolbar, "Page");

            page.Content.Should().Be("1 / 3");
            Press(toolbar, "Previous").Should().BeFalse();
            Get<Button>(toolbar, "Previous").IsEnabled.Should().BeFalse();
            Get<Button>(toolbar, "Next").IsEnabled.Should().BeTrue();

            Press(toolbar, "Next").Should().BeTrue();
            window.Viewer.CurrentIndex.Should().Be(1);
            page.Content.Should().Be("2 / 3");

            window.Viewer.CurrentIndex = 2;
            page.Content.Should().Be("3 / 3");
            Press(toolbar, "Next").Should().BeFalse();

            toolbar.Texts = new ViewerToolbarTexts { Page = "Seite {0} von {1}", Next = "Weiter" };
            page.Content.Should().Be("Seite 3 von 3");
            Get<Button>(toolbar, "Next").ToolTip.Should().Be("Weiter");

            window.Viewer.Manifest = null;
            page.Content.Should().Be("");
            Press(toolbar, "FitToView").Should().BeFalse();
        });
    }

    [Fact]
    public Task Zoom_Should_ChangeTheView_AndFitItAgain()
    {
        return WpfThread.RunAsync(async () =>
        {
            var toolbar = Create(FakeImages.CreateManifest(1));
            using var window = await ShowAsync(toolbar);
            var fit = window.Viewer.Viewport.Scale;

            Press(toolbar, "ZoomIn").Should().BeTrue();
            Press(toolbar, "ZoomIn").Should().BeTrue();
            var zoomed = window.Viewer.Viewport.Scale;
            zoomed.Should().BeGreaterThan(fit);
            Press(toolbar, "ZoomOut").Should().BeTrue();
            window.Viewer.Viewport.Scale.Should().BeLessThan(zoomed).And.BeGreaterThan(fit);
            Press(toolbar, "FitToView").Should().BeTrue();
            window.Viewer.Viewport.Scale.Should().BeApproximately(fit, 1e-9);
        });
    }

    [Fact]
    public Task Contents_Should_OpenEntries_AndKeepTheirWidth()
    {
        return WpfThread.RunAsync(async () =>
        {
            var toolbar = Create(CreateBook());
            using var window = await ShowAsync(toolbar);
            var tree = Get<TreeView>(toolbar, "Contents");
            var column = Get<ColumnDefinition>(toolbar, "ContentsColumn");
            var button = Get<ToggleButton>(toolbar, "ContentsButton");
            tree.IsVisible.Should().BeFalse();
            column.ActualWidth.Should().Be(0);

            button.IsChecked = true;
            await window.WaitUntilIdleAsync();
            toolbar.IsContentsVisible.Should().BeTrue();
            tree.IsVisible.Should().BeTrue();
            column.ActualWidth.Should().Be(260);

            var items = Find<TreeViewItem>(tree).ToList();
            items.Select(x => x.DataContext.ToString()).Should().Equal("one", "one and a half", "two");
            items[2].IsSelected = true;
            window.Viewer.CurrentIndex.Should().Be(3);

            // Clicking the selected entry again after turning the page.
            window.Viewer.CurrentIndex = 0;
            Find<TextBlock>(items[2]).First().RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });
            window.Viewer.CurrentIndex.Should().Be(3);

            window.Viewer.CurrentIndex = 0;
            tree.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(tree)!, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });
            window.Viewer.CurrentIndex.Should().Be(3);

            column.Width = new GridLength(180);
            toolbar.IsContentsVisible = false;
            button.IsChecked.Should().BeFalse();
            column.Width.Value.Should().Be(0);
            toolbar.IsContentsVisible = true;
            column.Width.Value.Should().Be(180);

            column.Width = new GridLength(200);
            window.Viewer.Refresh();
            column.Width.Value.Should().Be(200);
            column.Width = new GridLength(220);
            window.Viewer.Manifest = CreateBook();
            column.Width.Value.Should().Be(220);
        });
    }

    [Fact]
    public Task Contents_Should_BeHiddenWithoutRanges_AndFollowTheManifest()
    {
        return WpfThread.RunAsync(async () =>
        {
            var toolbar = Create(FakeImages.CreateManifest(2));
            toolbar.IsContentsVisible = true;
            using var window = await ShowAsync(toolbar);
            Get<ToggleButton>(toolbar, "ContentsButton").Visibility.Should().Be(Visibility.Collapsed);
            Get<TreeView>(toolbar, "Contents").Visibility.Should().Be(Visibility.Collapsed);

            window.Viewer.Manifest = CreateBook();
            Get<ToggleButton>(toolbar, "ContentsButton").Visibility.Should().Be(Visibility.Visible);
            Get<TreeView>(toolbar, "Contents").Visibility.Should().Be(Visibility.Visible);
            Get<TreeView>(toolbar, "Contents").Items.Count.Should().Be(2);
        });
    }

    [Theory]
    [InlineData(false, FlowDirection.LeftToRight)]
    [InlineData(true, FlowDirection.LeftToRight)]
    [InlineData(true, FlowDirection.RightToLeft)]
    [InlineData(false, FlowDirection.RightToLeft)]
    public Task Next_Should_BeOnTheSideOfTheNextPage_InEveryApplication(bool isRightToLeft, FlowDirection application)
    {
        return WpfThread.RunAsync(async () =>
        {
            var manifest = FakeImages.CreateManifest(3);
            if (isRightToLeft) manifest.SetViewingDirection(ViewingDirection.Rtl);
            var toolbar = Create(manifest);
            toolbar.FlowDirection = application;
            using var window = await ShowAsync(toolbar);

            var root = (Visual)PresentationSource.FromVisual(toolbar)!.RootVisual;
            var (previous, next) = (GetTransform("Previous"), GetTransform("Next"));
            (next.OffsetX < previous.OffsetX).Should().Be(isRightToLeft);
            (next.M11 < 0).Should().Be(isRightToLeft, "the arrow points to the next page");

            Matrix GetTransform(string name)
            {
                return ((MatrixTransform)Find<System.Windows.Shapes.Path>(Get<Button>(toolbar, name)).Last().TransformToAncestor(root)).Matrix;
            }
        });
    }

    [Fact]
    public Task Content_Should_BeReplaceable()
    {
        return WpfThread.RunAsync(async () =>
        {
            var toolbar = Create(FakeImages.CreateManifest(3));
            using var window = await ShowAsync(toolbar);

            toolbar.Content = CreateViewer(FakeImages.CreateManifest(5));
            Get<ContentControl>(toolbar, "Page").Content.Should().Be("1 / 5");
            window.Viewer.CurrentIndex = 2;
            Get<ContentControl>(toolbar, "Page").Content.Should().Be("1 / 5");

            toolbar.Content = "something else";
            Get<ToolBar>(toolbar, "Bar").Visibility.Should().Be(Visibility.Collapsed);
        });
    }

    // Like the example in docs/Viewer/README.md.
    [Fact]
    public Task Xaml_Should_Work()
    {
        return WpfThread.RunAsync(async () =>
        {
            var toolbar = (ViewerToolbar)XamlReader.Parse("""
                <iiif:ViewerToolbar xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                    xmlns:iiif="clr-namespace:IIIF.Manifests.Serializer.Viewer.Wpf;assembly=IIIF.Manifest.Serializer.Net.Viewer.Wpf"
                                    IsContentsVisible="{Binding IsOpen}">
                    <iiif:IiifManifestViewer Background="#202020" Manifest="{Binding Manifest}" />
                </iiif:ViewerToolbar>
                """);
            var model = new Model { IsOpen = true, Manifest = CreateBook() };
            toolbar.DataContext = model;
            ((IiifManifestViewer)toolbar.Content).Connection = CreateViewer(model.Manifest).Connection;
            using var window = await ShowAsync(toolbar);

            Get<ContentControl>(toolbar, "Page").Content.Should().Be("1 / 4");
            Get<TreeView>(toolbar, "Contents").IsVisible.Should().BeTrue();
            Get<ToggleButton>(toolbar, "ContentsButton").IsChecked = false;
            model.IsOpen.Should().BeFalse();
        });
    }

    private sealed class Model
    {
        public bool IsOpen { get; set; }

        public Manifest? Manifest { get; init; }
    }
}
