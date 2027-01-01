using System;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Textual.Resource;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Maui.Tests;
using IIIF.Manifests.Serializer.Viewer.Tests;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using Xunit;
using Canvas = IIIF.Manifests.Serializer.Nodes.Canvas;
using Label = IIIF.Manifests.Serializer.Properties.Label;
using Manifest = IIIF.Manifests.Serializer.Nodes.Manifest;
using Rect = Microsoft.Maui.Graphics.Rect;

namespace IIIF.Manifests.Serializer.Editor.Maui.Tests;

public class ManifestEditorTests
{
    private readonly Manifest _manifest = FakeImages.CreateManifest(3);

    private ManifestEditor Create()
    {
        var editor = new ManifestEditor { Manifest = _manifest };
        editor.Viewer.Connection = Screen.CreateConnection(new FakeImages());
        return editor;
    }

    private static void Resize(ManifestEditor editor, double width)
    {
        ((IView)editor).Measure(width, 800);
        ((IView)editor).Arrange(new Rect(0, 0, width, 800));
    }

    private static string[] GetRows(ManifestEditor editor)
    {
        return editor.Tree.Rows.Select(x => x.Text).ToArray();
    }

    private static View GetHost(ManifestEditor editor)
    {
        return (View)editor.Inspector!.Parent;
    }

    private static bool[] GetVisible(ManifestEditor editor)
    {
        return [editor.Viewer.IsVisible, editor.Tree.IsVisible, GetHost(editor).IsVisible];
    }

    [Fact]
    public Task Layout_Should_HaveTabs_TwoOrThreeColumns()
    {
        return UiThread.RunAsync(() =>
        {
            var editor = Create();
            editor.Inspector = new BoxView();

            Resize(editor, 400);
            GetVisible(editor).Should().Equal(true, false, false);
            editor.Viewer.MessageMargin.Bottom.Should().BeGreaterThan(0, "the toolbar floats above the messages");
            editor.Show(ManifestEditor.Tab.Inspector);
            GetVisible(editor).Should().Equal(false, false, true);

            Resize(editor, 800);
            GetVisible(editor).Should().Equal(true, true, true);
            ((View)editor.TabButtons[0].Parent.Parent).IsVisible.Should().BeFalse();
            editor.Viewer.MessageMargin.Bottom.Should().Be(0);
            (Grid.GetColumn(editor.Tree), Grid.GetRow(GetHost(editor))).Should().Be((0, 1));

            Resize(editor, 1200);
            (Grid.GetColumn(editor.Tree), Grid.GetColumn(editor.Viewer), Grid.GetColumn(GetHost(editor))).Should().Be((0, 1, 2));

            Resize(editor, 400);
            editor.Inspector = null;
            editor.CurrentTab.Should().Be(ManifestEditor.Tab.Canvas);
            editor.TabButtons[2].IsVisible.Should().BeFalse();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Tree_Should_ShowExpandedNodes_AndFollowTheDocument()
    {
        return UiThread.RunAsync(async () =>
        {
            var editor = Create();
            GetRows(editor).Should().Equal("Book", "0", "1", "2");
            var last = editor.Tree.Rows[3];

            editor.Tree.Rows[1].Node.IsExpanded = true;
            _manifest.MoveItem(2, 1);
            _manifest.InsertItem(0, new Canvas("new", new Label("new"), 10, 10));
            await UiThread.WaitUntilAsync(() => editor.Tree.Rows.Count == 6, "the rows are updated");

            GetRows(editor).Should().Equal("Book", "new", "0", "0/page", "2", "1");
            editor.Tree.Rows[4].Should().BeSameAs(last, "the list keeps its place");
            editor.Tree.Rows[3].Margin.Left.Should().BeGreaterThan(editor.Tree.Rows[2].Margin.Left);

            editor.Tree.Rows[0].Node.IsExpanded = false;
            await UiThread.WaitUntilAsync(() => editor.Tree.Rows.Count == 1, "the rows are updated");

            editor.Manifest = null;
            editor.Tree.Rows.Should().BeEmpty();
        });
    }

    [Fact]
    public Task Row_Should_SelectAndOpenItsCanvas()
    {
        return UiThread.RunAsync(() =>
        {
            var editor = Create();
            Resize(editor, 400);
            editor.Show(ManifestEditor.Tab.Structure);

            editor.Tree.List.SelectedItem = editor.Tree.Rows[3];

            editor.Selection.Items.Should().Equal(_manifest.Items.Last());
            editor.Viewer.CurrentIndex.Should().Be(2);
            editor.Viewer.Highlights.Should().Equal(new CanvasTarget(_manifest.Items.Last().Id, null));
            editor.CurrentTab.Should().Be(ManifestEditor.Tab.Canvas);

            editor.Show(ManifestEditor.Tab.Structure);
            editor.Tree.List.SelectedItem = editor.Tree.Rows[0];
            editor.CurrentTab.Should().Be(ManifestEditor.Tab.Structure, "a manifest isn't on a canvas");
            editor.Viewer.Highlights.Should().BeEmpty();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Tap_Should_SelectOnTheCanvasAndInTheTree_AndGoDeeperWhenRepeated()
    {
        return UiThread.RunAsync(async () =>
        {
            var canvas = (Canvas)_manifest.Items.First();
            var comment = new Annotation("comment", new TextualBody("text"), canvas.Id + "#xywh=400,400,200,200");
            canvas.AddAnnotationPageReference(new AnnotationPage("comments").AddItem(comment));
            var editor = Create();
            using var screen = await Screen.ShowAsync(editor.Viewer);

            screen.Tap(200, 150);
            editor.Selection.Current.Should().BeSameAs(comment);
            editor.Viewer.Highlights.Should().Equal(new CanvasTarget(canvas.Id, new ContentRegion(400, 400, 200, 200)));
            ((TreeRow)editor.Tree.List.SelectedItem).Node.Item.Should().BeSameAs(comment);

            screen.Tap(201, 151);
            editor.Selection.Current!.Id.Should().Be("https://example.org/annotation/0");
            screen.Tap(200, 150);
            editor.Selection.Current.Should().BeSameAs(canvas);
            screen.Tap(200, 150);
            editor.Selection.Current.Should().BeSameAs(comment);

            screen.Tap(120, 50);
            editor.Selection.Current.Id.Should().Be("https://example.org/annotation/0");
            screen.Tap(10, 150);
            editor.Selection.Items.Should().BeEmpty("that is beside the canvas");
            editor.Tree.List.SelectedItem.Should().BeNull();
        });
    }

    [Fact]
    public Task Manifest_Should_ClearTheSelection_WhenReplaced()
    {
        return UiThread.RunAsync(() =>
        {
            var editor = Create();
            editor.Tree.List.SelectedItem = editor.Tree.Rows[1];

            editor.Manifest = FakeImages.CreateManifest(1);

            editor.Selection.Items.Should().BeEmpty();
            editor.Viewer.Highlights.Should().BeEmpty();
            GetRows(editor).Should().Equal("Book", "0");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Row_Should_GoToItsCanvas_WhenItIsAlreadySelected()
    {
        return UiThread.RunAsync(() =>
        {
            var editor = Create();
            Resize(editor, 400);
            editor.Selection.Select(_manifest.Items.Last());
            editor.Show(ManifestEditor.Tab.Structure);

            editor.Tree.OnRowTapped(editor.Tree.Rows[3]);

            editor.Viewer.CurrentIndex.Should().Be(2);
            editor.CurrentTab.Should().Be(ManifestEditor.Tab.Canvas);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Row_Should_ShowTheWholeCanvas_AfterAnAnnotationWasZoomedInto()
    {
        return UiThread.RunAsync(async () =>
        {
            var canvas = (Canvas)_manifest.Items.First();
            canvas.AddAnnotationPageReference(new AnnotationPage("comments")
                .AddItem(new Annotation("comment", new TextualBody("text"), canvas.Id + "#xywh=400,400,100,100")));
            var editor = Create();
            using var screen = await Screen.ShowAsync(editor.Viewer);
            var whole = editor.Viewer.Viewport;
            var tree = editor.Tree.Tree!;

            editor.Tree.Reveal(tree.Find(canvas.Annotations.First().Items.First())!);
            editor.Tree.List.SelectedItem = editor.Tree.Rows.Single(x => x.Node.Item.Id == "comment");
            editor.Viewer.Viewport.Scale.Should().BeGreaterThan(whole.Scale);

            editor.Tree.List.SelectedItem = editor.Tree.Rows[1];
            editor.Viewer.Viewport.Should().Be(whole);
        });
    }

    [Fact]
    public Task Xaml_Should_WorkLikeInTheDocumentation()
    {
        return UiThread.RunAsync(() =>
        {
            var undo = new Command(() => { });
            var page = new ContentPage().LoadFromXaml("""
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:editor="clr-namespace:IIIF.Manifests.Serializer.Editor.Maui;assembly=IIIF.Manifest.Serializer.Net.Editor.Maui">
                    <editor:EditorToolbar UndoCommand="{Binding UndoCommand}" SaveCommand="{Binding SaveCommand}">
                        <editor:ManifestEditor Manifest="{Binding Manifest}" />
                    </editor:EditorToolbar>
                </ContentPage>
                """);
            page.BindingContext = new { UndoCommand = undo, SaveCommand = undo, Manifest = _manifest };

            var toolbar = page.Content.Should().BeOfType<EditorToolbar>().Subject;
            toolbar.UndoCommand.Should().BeSameAs(undo);
            toolbar.Body.Should().BeOfType<ManifestEditor>().Which.Manifest.Should().BeSameAs(_manifest);
            return Task.CompletedTask;
        });
    }
}
