using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Textual.Resource;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Maui.Tests;
using IIIF.Manifests.Serializer.Viewer.Tests;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using Newtonsoft.Json.Linq;
using SkiaSharp;
using Xunit;
using Behavior = IIIF.Manifests.Serializer.Properties.Behavior;
using Canvas = IIIF.Manifests.Serializer.Nodes.Canvas;
using Label = IIIF.Manifests.Serializer.Properties.Label;
using Manifest = IIIF.Manifests.Serializer.Nodes.Manifest;
using Rect = Microsoft.Maui.Graphics.Rect;

namespace IIIF.Manifests.Serializer.Editor.Maui.Tests;

public class ManifestEditorTests
{
    private readonly Manifest _manifest = FakeImages.CreateManifest(3);

    public ManifestEditorTests()
    {
        _manifest.AcceptChanges();
    }

    private ManifestEditor Create()
    {
        var editor = new ManifestEditor { Document = new EditorDocument(_manifest) };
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

            editor.Document = null;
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
    public Task Document_Should_ClearTheSelection_WhenReplaced()
    {
        return UiThread.RunAsync(() =>
        {
            var editor = Create();
            editor.Tree.List.SelectedItem = editor.Tree.Rows[1];

            editor.Document = new EditorDocument(FakeImages.CreateManifest(1));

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
    public Task Viewer_Should_FollowTheDocument_WhenItIsEditedAndUndone()
    {
        return UiThread.RunAsync(async () =>
        {
            var editor = Create();
            using var screen = await Screen.ShowAsync(editor.Viewer);
            var history = editor.Document!.History;
            editor.Selection.Select(_manifest.Items.First());
            var canvas = (Canvas)_manifest.Items.First();

            history.Execute(EditCommands.Move(_manifest, canvas, 2));
            await UiThread.WaitUntilAsync(() => editor.Viewer.CurrentIndex == 2, "the viewer is updated");
            editor.Viewer.CurrentCanvas.Should().BeSameAs(canvas);

            history.Execute(EditCommands.Remove(_manifest, canvas));
            await UiThread.WaitUntilAsync(() => editor.Viewer.CanvasCount == 2, "the viewer is updated");
            editor.Viewer.Highlights.Should().BeEmpty();

            history.Undo();
            history.Undo();
            await UiThread.WaitUntilAsync(() => editor.Viewer.CanvasCount == 3, "the viewer is updated");
            editor.Viewer.CurrentCanvas.Should().NotBeNull();
            editor.Document.HasChanges.Should().BeFalse();
        });
    }

    [Fact]
    public Task Document_Should_IgnoreCollections()
    {
        return UiThread.RunAsync(() =>
        {
            var document = new EditorDocument(new Collection("https://example.org/collection", new Label("c")));
            new ManifestEditor { Document = document }.Document.Should().BeNull();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task DocumentWithoutLabels_Should_BeShownWithIds_AndStayWithoutLabels()
    {
        return UiThread.RunAsync(async () =>
        {
            var json = JObject.Parse(IiifSerializer.Serialize(_manifest));
            foreach (var label in json.Descendants().OfType<JProperty>().Where(x => x.Name == "label").ToList()) label.Remove();
            var manifest = IiifSerializer.DeserializeManifest(json.ToString());
            var editor = Create();
            editor.Document = new EditorDocument(manifest);
            using var screen = await Screen.ShowAsync(editor.Viewer);

            editor.Selection.Select(manifest.Items.First());
            await screen.WaitUntilIdleAsync();

            GetRows(editor).Should().NotBeEmpty().And.NotContain(string.Empty);
            editor.Viewer.CurrentCanvas.Should().BeSameAs(manifest.Items.First());
            editor.Document.HasChanges.Should().BeFalse();
            editor.Document.Serialize().Should().NotContain("\"label\"");
        });
    }

    [Theory]
    [InlineData("File")]
    [InlineData("Photo library")]
    public Task AddImage_Should_InsertAPickedFileAfterTheSelectedCanvas(string source)
    {
        return UiThread.RunAsync(async () =>
        {
            var editor = Create();
            var dialogs = UseDialogs(editor, source);
            dialogs.File = new ImageFile("Page 7.png", FakeImages.Encode(SKColors.Yellow));
            dialogs.Url = " https://example.org/uploads/7.png ";
            using var screen = await Screen.ShowAsync(editor.Viewer);
            editor.Selection.Select(((Canvas)_manifest.Items.First()).Items.First());

            editor.AddImageCommand.Execute(null);
            await screen.WaitUntilIdleAsync();

            var canvas = (Canvas)_manifest.Items.ElementAt(1);
            (canvas.Label.Single().Value, canvas.Width, canvas.Height).Should().Be(("Page 7", 50, 50));
            editor.Selection.Current.Should().BeSameAs(canvas);
            editor.Viewer.CurrentCanvas.Should().BeSameAs(canvas);
            ((TreeRow)editor.Tree.List.SelectedItem).Text.Should().Be("Page 7");
            screen.GetColor(0.5, 0.5).Should().Be(SKColors.Yellow, "the file is shown before it is published");
            editor.Document!.Serialize().Should().Contain("https://example.org/uploads/7.png");

            editor.Document.History.Undo();
            editor.Document.HasChanges.Should().BeFalse();
            editor.Document.History.CanUndo.Should().BeFalse("adding an image is one step");
        });
    }

    [Fact]
    public Task AddImage_Should_UseTheUploader_UnlessTheFileIsNoImage()
    {
        return UiThread.RunAsync(() =>
        {
            var editor = Create();
            var dialogs = UseDialogs(editor, "File");
            var uploaded = new List<string>();
            editor.ImageUploader = (file, _) =>
            {
                uploaded.Add(file.Name);
                return Task.FromResult("https://example.org/uploaded.png");
            };

            dialogs.File = new ImageFile("text.png", [1, 2, 3, 4, 5]);
            editor.AddImageCommand.Execute(null);
            uploaded.Should().BeEmpty();
            dialogs.Errors.Should().ContainSingle().Which.Should().StartWith("The image couldn't be added");

            dialogs.File = new ImageFile("a.png", FakeImages.Encode(SKColors.Red));
            editor.AddImageCommand.Execute(null);
            uploaded.Should().Equal("a.png");
            _manifest.Items.Should().HaveCount(4);
            _manifest.Items.Last().Should().BeSameAs(editor.Selection.Current, "without a selection, it is added at the end");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task AddImage_Should_AddAnImageService()
    {
        return UiThread.RunAsync(() =>
        {
            var editor = Create();
            editor.ImageInfoProvider = new FakeImages();
            var dialogs = UseDialogs(editor, "IIIF image service");
            dialogs.Url = "https://example.org/2/info.json";

            editor.AddImageCommand.Execute(null);

            var canvas = (Canvas)_manifest.Items.Last();
            (canvas.Label.Single().Value, canvas.Width).Should().Be(("2", 1000));
            canvas.GetPaintedImages().Single().Service!.Id.Should().Be("https://example.org/2");

            dialogs.Url = "example";
            editor.AddImageCommand.Execute(null);
            dialogs.Errors.Should().ContainSingle().Which.Should().Contain("https://");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task AddImage_Should_ChangeNothing_WhenCanceledOrWhenAnotherDocumentWasOpened()
    {
        return UiThread.RunAsync(() =>
        {
            var editor = Create();
            var dialogs = UseDialogs(editor, "Cancel");
            editor.AddImageCommand.Execute(null);

            dialogs.Choice = "File";
            editor.AddImageCommand.Execute(null);

            dialogs.File = new ImageFile("a.png", FakeImages.Encode(SKColors.Red));
            editor.AddImageCommand.Execute(null); // no URL

            var other = FakeImages.CreateManifest(1);
            var upload = new TaskCompletionSource<string>();
            editor.ImageUploader = (_, _) => upload.Task;
            editor.AddImageCommand.Execute(null);
            editor.AddImageCommand.CanExecute(null).Should().BeFalse("an image is being added");
            editor.Document = new EditorDocument(other);
            upload.SetResult("https://example.org/a.png");

            return Finish();

            async Task Finish()
            {
                await UiThread.WaitUntilAsync(() => editor.AddImageCommand.CanExecute(null), "the upload has ended");
                _manifest.Items.Should().HaveCount(3);
                other.Items.Should().HaveCount(1);
                dialogs.Errors.Should().BeEmpty();
            }
        });
    }

    [Fact]
    public Task Validate_Should_ListTheIssues_AndOpenTheResource()
    {
        return UiThread.RunAsync(() =>
        {
            ((Canvas)_manifest.Items.Last()).AddBehavior(new Behavior("multi-part"));
            var editor = Create();
            Resize(editor, 400);

            editor.ValidateCommand.Execute(null);
            editor.CurrentTab.Should().Be(ManifestEditor.Tab.Inspector);
            editor.Issues.IsVisible.Should().BeTrue();
            editor.IsShowingIssues.Should().BeTrue();
            var issue = editor.Issues.Issues.Single(x => x.Resource == _manifest.Items.Last());

            editor.Issues.OnTapped(issue);
            editor.IsShowingIssues.Should().BeFalse();
            editor.Selection.Current.Should().BeSameAs(issue.Resource);
            editor.Viewer.CurrentIndex.Should().Be(2);
            editor.CurrentTab.Should().Be(ManifestEditor.Tab.Inspector);
            ((PropertyPanel)editor.Inspector!).Issues.Count.Should().Be(1);

            editor.ValidateCommand.Execute(null);
            editor.Properties!.Behaviors.Single(x => x.Value == "multi-part").IsSelected = false;
            editor.Issues.Title.Should().Be("No issues found");
            editor.Issues.Close.Button.SendClicked();
            editor.IsShowingIssues.Should().BeFalse();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task SaveAndExport_Should_ReportFailures()
    {
        return UiThread.RunAsync(() =>
        {
            var editor = Create();
            var dialogs = UseDialogs(editor, null);
            editor.Document!.Writer = (_, _) => throw new InvalidOperationException("disk full");
            editor.Selection.Select(_manifest);
            editor.Properties!.Label.Rows[0].Text = "changed";

            editor.Document.SaveCommand.Execute(null);
            dialogs.Errors.Should().Equal("The document couldn't be saved: disk full");

            editor.ExportCommand.Execute(null);
            dialogs.Shared.Should().Be(editor.Document.Serialize()).And.Contain("changed");
            editor.Document.HasChanges.Should().BeTrue("exporting isn't saving");

            editor.Document = null;
            editor.ExportCommand.CanExecute(null).Should().BeFalse();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void PhotoOptions_Should_OnlyConvertPhotosOnIos()
    {
        var ios = EditorDialogs.CreatePhotoOptions(true);
        (ios.CompressionQuality, ios.RotateImage, ios.PreserveMetaData, ios.MaximumWidth).Should().Be((94, true, false, null));

        EditorDialogs.CreatePhotoOptions(false).CompressionQuality.Should().Be(100);
    }

    private static FakeDialogs UseDialogs(ManifestEditor editor, string? choice)
    {
        var dialogs = new FakeDialogs(editor) { Choice = choice };
        editor.Dialogs = dialogs;
        return dialogs;
    }

    private sealed class FakeDialogs(Element owner) : EditorDialogs(owner)
    {
        public string? Choice { get; set; }
        public string? Url { get; set; }
        public ImageFile? File { get; set; }
        public string? Shared { get; private set; }
        public List<string> Errors { get; } = [];

        public override Task<string?> ChooseAsync(string title, string cancel, string[] entries)
        {
            return Task.FromResult(Choice);
        }

        public override Task<string?> AskForUrlAsync(string title, string message, string accept, string cancel)
        {
            return Task.FromResult(Url);
        }

        public override Task ShowErrorAsync(string title, string message, string close)
        {
            Errors.Add($"{title}: {message}");
            return Task.CompletedTask;
        }

        public override Task<ImageFile?> PickFileAsync()
        {
            return Task.FromResult(Choice == "File" ? File : null);
        }

        public override Task<ImageFile?> PickPhotoAsync()
        {
            return Task.FromResult(Choice == "Photo library" ? File : null);
        }

        public override Task ShareAsync(string title, string fileName, string content)
        {
            Shared = content;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public Task Xaml_Should_WorkLikeInTheDocumentation()
    {
        return UiThread.RunAsync(() =>
        {
            var page = new ContentPage().LoadFromXaml("""
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:editor="clr-namespace:IIIF.Manifests.Serializer.Editor.Maui;assembly=IIIF.Manifest.Serializer.Net.Editor.Maui">
                    <editor:EditorToolbar UndoCommand="{Binding Document.History.UndoCommand}"
                                          RedoCommand="{Binding Document.History.RedoCommand}"
                                          SaveCommand="{Binding Document.SaveCommand}"
                                          AddImageCommand="{Binding AddImageCommand, Source={x:Reference Editor}}"
                                          ValidateCommand="{Binding ValidateCommand, Source={x:Reference Editor}}"
                                          ExportCommand="{Binding ExportCommand, Source={x:Reference Editor}}">
                        <editor:ManifestEditor x:Name="Editor" Document="{Binding Document}" />
                    </editor:EditorToolbar>
                </ContentPage>
                """);
            var document = new EditorDocument(_manifest) { Writer = (_, _) => Task.CompletedTask };
            page.BindingContext = new { Document = document };

            var toolbar = page.Content.Should().BeOfType<EditorToolbar>().Subject;
            var editor = toolbar.Body.Should().BeOfType<ManifestEditor>().Subject;
            editor.Document.Should().BeSameAs(document);
            toolbar.AddImageCommand.Should().BeSameAs(editor.AddImageCommand);
            toolbar.ExportCommand.Should().BeSameAs(editor.ExportCommand);
            (toolbar.Undo.Button.IsEnabled, toolbar.Save.IsEnabled).Should().Be((false, false));

            editor.Selection.Select(_manifest);
            editor.Properties!.Label.Rows[0].Text = "changed";
            (toolbar.Undo.Button.IsEnabled, toolbar.Save.IsEnabled).Should().Be((true, true));

            toolbar.Undo.Button.SendClicked();
            _manifest.Label.Single().Value.Should().Be("Book");
            (toolbar.Undo.Button.IsEnabled, toolbar.Redo.Button.IsEnabled, toolbar.Save.IsEnabled).Should().Be((false, true, false));
            return Task.CompletedTask;
        });
    }
}
