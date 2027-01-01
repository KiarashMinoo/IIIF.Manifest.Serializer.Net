using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Textual.Resource;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Tests;
using IIIF.Manifests.Serializer.Viewer.Wpf;
using IIIF.Manifests.Serializer.Viewer.Wpf.Tests;
using SkiaSharp;
using Xunit;
using Behavior = IIIF.Manifests.Serializer.Properties.Behavior;
using Canvas = IIIF.Manifests.Serializer.Nodes.Canvas;
using Label = IIIF.Manifests.Serializer.Properties.Label;
using Manifest = IIIF.Manifests.Serializer.Nodes.Manifest;
using Metadata = IIIF.Manifests.Serializer.Properties.MetadataProperty.Metadata;

namespace IIIF.Manifests.Serializer.Editor.Wpf.Tests;

public class ManifestEditorTests
{
    private readonly Manifest _manifest = FakeImages.CreateManifest(3);

    public ManifestEditorTests()
    {
        _manifest.AcceptChanges();
    }

    private Canvas First => (Canvas)_manifest.Items.First();

    private ManifestEditor Create()
    {
        var images = new FakeImages();
        var editor = new ManifestEditor { Document = new EditorDocument(_manifest) };
        editor.Viewer.Connection = new ViewerConnection(new CanvasImageLoader(new TileSourceResolver(images)), images);
        return editor;
    }

    private static async Task<ViewerWindow> ShowAsync(ManifestEditor editor, object? content = null)
    {
        return await ViewerWindow.ShowAsync(editor.Viewer, content ?? editor, 1200, 500);
    }

    private static string[] GetRows(ManifestEditor editor)
    {
        return Ui.Find<TreeViewItem>(editor.Tree).Select(x => Ui.Find<TextBlock>(x).First().Text).ToArray();
    }

    private static TreeViewItem GetRow(ManifestEditor editor, IBaseItem item)
    {
        return Ui.Find<TreeViewItem>(editor.Tree).Single(x => ((ResourceNode)x.DataContext).Item == item);
    }

    // Like a click, which keeps the binding of the row.
    private static void SelectRow(ManifestEditor editor, IBaseItem item)
    {
        GetRow(editor, item).SetCurrentValue(TreeViewItem.IsSelectedProperty, true);
    }

    private static IBaseItem? GetSelectedRow(ManifestEditor editor)
    {
        return Ui.Find<TreeViewItem>(editor.Tree).Where(x => x.IsSelected).Select(x => ((ResourceNode)x.DataContext).Item).SingleOrDefault();
    }

    private static void Click(ManifestEditor editor, double x, double y)
    {
        var viewer = editor.Viewer;
        viewer.BeginDrag(new Point(viewer.ActualWidth * x, viewer.ActualHeight * y), TimeSpan.Zero);
        viewer.EndDrag(TimeSpan.FromMilliseconds(50));
    }

    [Fact]
    public Task Tree_Should_ShowExpandedNodes_AndFollowTheDocument()
    {
        return WpfThread.RunAsync(async () =>
        {
            var editor = Create();
            using var window = await ShowAsync(editor);
            GetRows(editor).Should().Equal("Book", "0", "1", "2");
            AutomationProperties.GetName(GetRow(editor, _manifest)).Should().Be("Book", "screen readers read it");

            GetRow(editor, First).IsExpanded = true;
            _manifest.MoveItem(2, 1);
            _manifest.InsertItem(0, new Canvas("new", new Label("new"), 10, 10));
            await window.WaitUntilIdleAsync();
            GetRows(editor).Should().Equal("Book", "new", "0", "0/page", "2", "1");

            GetRow(editor, _manifest).IsExpanded = false;
            await Ui.SettleAsync();
            GetRows(editor).Should().Equal("Book");

            editor.Document = null;
            await Ui.SettleAsync();
            GetRows(editor).Should().BeEmpty();
        });
    }

    [Fact]
    public Task Row_Should_SelectAndOpenItsCanvas()
    {
        return WpfThread.RunAsync(async () =>
        {
            var editor = Create();
            using var window = await ShowAsync(editor);
            var last = _manifest.Items.Last();

            SelectRow(editor, last);
            editor.Selection.Items.Should().Equal(last);
            editor.Viewer.CurrentIndex.Should().Be(2);
            editor.Viewer.Highlights.Should().Equal(new CanvasTarget(last.Id, null));

            editor.Viewer.CurrentIndex = 0;
            Ui.Find<TextBlock>(GetRow(editor, last)).First().RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });
            editor.Viewer.CurrentIndex.Should().Be(2, "clicking the selected row opens its canvas again");

            SelectRow(editor, _manifest);
            editor.Selection.Current.Should().BeSameAs(_manifest);
            editor.Viewer.CurrentIndex.Should().Be(2, "a manifest isn't on a canvas");
            editor.Viewer.Highlights.Should().BeEmpty();

            editor.Selection.Select(last);
            GetSelectedRow(editor).Should().BeSameAs(last, "the tree still follows the selection");
        });
    }

    [Fact]
    public Task Tree_Should_ShowRanges_AndOpenTheirCanvases()
    {
        return WpfThread.RunAsync(async () =>
        {
            var entry = new CanvasReference(_manifest.Items.Last().Id);
            var section = new Structure("https://example.org/range/2", new Label("Section")).AddItem(entry);
            var chapter = new Structure("https://example.org/range/1", new Label("Chapter")).AddItem(section);
            _manifest.AddStructure(chapter);
            var editor = Create();
            using var window = await ShowAsync(editor);
            GetRows(editor).Should().Equal("Book", "0", "1", "2", "Chapter");

            GetRow(editor, chapter).IsExpanded = true;
            await Ui.SettleAsync();
            SelectRow(editor, section);

            editor.Selection.Current.Should().BeSameAs(section);
            editor.Viewer.CurrentIndex.Should().Be(0, "only the entries of a range stand for a canvas");
            ((PropertyPanel)editor.Inspector!).Heading.Text.Should().Be("Range");
            editor.Properties!.Label.Rows[0].Text = "Part";
            await Ui.SettleAsync();
            GetRows(editor).Should().Contain("Part");

            GetRow(editor, section).IsExpanded = true;
            await Ui.SettleAsync();
            SelectRow(editor, entry);
            editor.Viewer.CurrentIndex.Should().Be(2);
        });
    }

    [Fact]
    public Task Click_Should_SelectOnTheCanvasAndInTheTree_AndGoDeeperWhenRepeated()
    {
        return WpfThread.RunAsync(async () =>
        {
            var comment = new Annotation("comment", new TextualBody("text"), First.Id + "#xywh=400,400,200,200");
            First.AddAnnotationPageReference(new AnnotationPage("comments").AddItem(comment));
            var editor = Create();
            using var window = await ShowAsync(editor);

            Click(editor, 0.5, 0.5);
            await Ui.SettleAsync();
            editor.Selection.Current.Should().BeSameAs(comment);
            editor.Viewer.Highlights.Should().Equal(new CanvasTarget(First.Id, new ContentRegion(400, 400, 200, 200)));
            GetSelectedRow(editor).Should().BeSameAs(comment);

            Click(editor, 0.5, 0.5);
            editor.Selection.Current!.Id.Should().Be("https://example.org/annotation/0");
            Click(editor, 0.5, 0.5);
            editor.Selection.Current.Should().BeSameAs(First);
            Click(editor, 0.5, 0.5);
            editor.Selection.Current.Should().BeSameAs(comment);

            Click(editor, 0.01, 0.5);
            await Ui.SettleAsync();
            editor.Selection.Items.Should().BeEmpty("that is beside the canvas");
            GetSelectedRow(editor).Should().BeNull();
        });
    }

    [Fact]
    public Task Reveal_Should_ScrollToARowThatIsFarAway()
    {
        return WpfThread.RunAsync(async () =>
        {
            for (var i = 3; i < 2000; i++) _manifest.AddItem(new Canvas($"https://example.org/canvas/{i}", new Label($"{i}"), 1000, 1000));
            var editor = Create();
            using var window = await ShowAsync(editor);
            Ui.Find<TreeViewItem>(editor.Tree).Count().Should().BeLessThan(200, "only rows on screen are created");

            editor.Viewer.CurrentIndex = 1500;
            await window.WaitUntilIdleAsync();
            Click(editor, 0.5, 0.5);
            await Ui.SettleAsync();

            GetSelectedRow(editor).Should().BeSameAs(_manifest.Items.ElementAt(1500));
            var top = GetRow(editor, _manifest.Items.ElementAt(1500)).TranslatePoint(new Point(0, 0), editor.Tree).Y;
            top.Should().BeInRange(0, editor.Tree.ActualHeight - 5);
        });
    }

    [Fact]
    public Task Removing_Should_ClearTheSelection_AndUndoingBringEverythingBack()
    {
        return WpfThread.RunAsync(async () =>
        {
            var editor = Create();
            using var window = await ShowAsync(editor);
            var history = editor.Document!.History;
            var canvas = First;
            SelectRow(editor, canvas);

            history.Execute(EditCommands.Move(_manifest, canvas, 2));
            await window.WaitUntilIdleAsync();
            editor.Viewer.CurrentCanvas.Should().BeSameAs(canvas);
            editor.Viewer.CurrentIndex.Should().Be(2);
            GetSelectedRow(editor).Should().BeSameAs(canvas);

            var selected = new List<IBaseItem?>();
            editor.Selection.Changed += (_, _) => selected.Add(editor.Selection.Current);
            history.Execute(EditCommands.Remove(_manifest, canvas));
            await window.WaitUntilIdleAsync();
            selected.Should().Equal([null], "the tree doesn't select the parent instead");
            (GetSelectedRow(editor) is null).Should().BeTrue();
            editor.Viewer.CanvasCount.Should().Be(2);
            editor.Viewer.Highlights.Should().BeEmpty();

            history.Undo();
            history.Undo();
            await window.WaitUntilIdleAsync();
            editor.Viewer.CanvasCount.Should().Be(3);
            GetRows(editor).Should().Equal("Book", "0", "1", "2");
            editor.Document.HasChanges.Should().BeFalse();
        });
    }

    [Fact]
    public Task Document_Should_ClearTheSelection_WhenReplaced_AndIgnoreCollections()
    {
        return WpfThread.RunAsync(async () =>
        {
            var editor = Create();
            using var window = await ShowAsync(editor);
            SelectRow(editor, First);

            editor.Document = new EditorDocument(FakeImages.CreateManifest(1));
            await window.WaitUntilIdleAsync();
            editor.Selection.Items.Should().BeEmpty();
            editor.Viewer.Highlights.Should().BeEmpty();
            GetRows(editor).Should().Equal("Book", "0");

            editor.Document = new EditorDocument(new Collection("https://example.org/collection", new Label("c")));
            editor.Document.Should().BeNull();
            editor.ExportCommand.CanExecute(null).Should().BeFalse();
        });
    }

    [Fact]
    public Task Inspector_Should_KeepItsWidth_WhenItIsHidden()
    {
        return WpfThread.RunAsync(async () =>
        {
            var editor = Create();
            using var window = await ShowAsync(editor);
            var panel = (PropertyPanel)editor.Inspector!;
            var before = panel.ActualWidth;
            var splitter = Ui.Find<GridSplitter>(editor).Last();
            splitter.RaiseEvent(new DragStartedEventArgs(0, 0) { RoutedEvent = Thumb.DragStartedEvent });
            splitter.RaiseEvent(new DragDeltaEventArgs(50, 0) { RoutedEvent = Thumb.DragDeltaEvent });
            splitter.RaiseEvent(new DragCompletedEventArgs(50, 0, false) { RoutedEvent = Thumb.DragCompletedEvent });
            await Ui.SettleAsync();
            panel.ActualWidth.Should().BeApproximately(before - 50, 1);
            var width = panel.ActualWidth;

            editor.Inspector = null;
            await Ui.SettleAsync();
            (editor.Tree.ActualWidth + editor.Viewer.ActualWidth + 5).Should().BeApproximately(editor.ActualWidth, 1);

            editor.ValidateCommand.Execute(null);
            await Ui.SettleAsync();
            editor.Issues.ActualWidth.Should().BeApproximately(width, 1);

            editor.Inspector = panel;
            editor.Issues.CloseButton.Press();
            await Ui.SettleAsync();
            panel.ActualWidth.Should().BeApproximately(width, 1);
        });
    }

    [Fact]
    public Task Shortcuts_Should_WorkOnTheDocument_AlsoInTextFields()
    {
        return WpfThread.RunAsync(async () =>
        {
            var editor = Create();
            var saved = new List<string>();
            editor.Document!.Writer = (json, _) =>
            {
                saved.Add(json);
                return Task.CompletedTask;
            };
            // Like a panel of the application, whose text boxes have an undo of their own.
            var box = new TextBox();
            editor.Inspector = box;
            using var window = await ShowAsync(editor);
            box.SelectedText = "typed";
            editor.Selection.Select(_manifest);

            ApplicationCommands.Undo.CanExecute(null, box).Should().BeFalse("nothing was done in the document");
            ApplicationCommands.Undo.Execute(null, box);
            box.Text.Should().Be("typed");
            editor.Properties!.Label.Rows[0].Text = "changed";

            ApplicationCommands.Save.Execute(null, box);
            saved.Should().ContainSingle().Which.Should().Contain("changed");
            ApplicationCommands.Save.CanExecute(null, box).Should().BeFalse();

            ApplicationCommands.Undo.Execute(null, box);
            (_manifest.Label.Single().Value, box.Text).Should().Be(("Book", "typed"));
            ApplicationCommands.Redo.Execute(null, editor.Viewer);
            _manifest.Label.Single().Value.Should().Be("changed");
        });
    }

    [Fact]
    public Task AddImage_Should_InsertAPickedFileAfterTheSelectedCanvas()
    {
        return WpfThread.RunAsync(async () =>
        {
            var editor = Create();
            var dialogs = UseDialogs(editor, editor.Texts.FromFile);
            dialogs.File = new ImageFile("Page 7.png", FakeImages.Encode(SKColors.Yellow));
            dialogs.Url = " https://example.org/uploads/7.png ";
            using var window = await ShowAsync(editor);
            editor.Selection.Select(First.Items.First());

            editor.AddImageCommand.Execute(null);
            await window.WaitUntilIdleAsync();

            var canvas = (Canvas)_manifest.Items.ElementAt(1);
            (canvas.Label.Single().Value, canvas.Width, canvas.Height).Should().Be(("Page 7", 50, 50));
            editor.Selection.Current.Should().BeSameAs(canvas);
            editor.Viewer.CurrentCanvas.Should().BeSameAs(canvas);
            GetSelectedRow(editor).Should().BeSameAs(canvas);
            window.GetColor(0.5, 0.4).Should().Be(Colors.Yellow, "the file is shown before it is published");
            editor.Document!.Serialize().Should().Contain("https://example.org/uploads/7.png");

            editor.Document.History.Undo();
            editor.Document.HasChanges.Should().BeFalse();
            editor.Document.History.CanUndo.Should().BeFalse("adding an image is one step");
        });
    }

    [Fact]
    public Task AddImage_Should_UseTheUploader_UnlessTheFileIsNoImage()
    {
        return WpfThread.RunAsync(() =>
        {
            var editor = Create();
            var dialogs = UseDialogs(editor, editor.Texts.FromFile);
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
        return WpfThread.RunAsync(() =>
        {
            var editor = Create();
            editor.ImageInfoProvider = new FakeImages();
            var dialogs = UseDialogs(editor, editor.Texts.FromService);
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
        return WpfThread.RunAsync(async () =>
        {
            var editor = Create();
            var dialogs = UseDialogs(editor, null);
            editor.AddImageCommand.Execute(null);

            dialogs.Choice = editor.Texts.FromFile;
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

            await WpfThread.WaitUntilAsync(() => editor.AddImageCommand.CanExecute(null), "the upload has ended");
            _manifest.Items.Should().HaveCount(3);
            other.Items.Should().HaveCount(1);
            dialogs.Errors.Should().BeEmpty();
        });
    }

    [Fact]
    public Task Validate_Should_ListTheIssues_AndOpenTheResource()
    {
        return WpfThread.RunAsync(async () =>
        {
            ((Canvas)_manifest.Items.Last()).AddBehavior(new Behavior("multi-part"));
            var editor = Create();
            using var window = await ShowAsync(editor);

            editor.ValidateCommand.Execute(null);
            await Ui.SettleAsync();
            editor.IsShowingIssues.Should().BeTrue();
            var issue = editor.Issues.Issues.Single(x => x.Resource == _manifest.Items.Last());

            Ui.Find<Button>(editor.Issues.List).Single(x => ((IssueItem)x.DataContext).Issue == issue).Press();
            editor.IsShowingIssues.Should().BeFalse();
            editor.Selection.Current.Should().BeSameAs(issue.Resource);
            editor.Viewer.CurrentIndex.Should().Be(2);
            ((PropertyPanel)editor.Inspector!).IssueItems.Items.Count.Should().Be(1);

            editor.ValidateCommand.Execute(null);
            editor.Properties!.Behaviors.Single(x => x.Value == "multi-part").IsSelected = false;
            editor.Issues.Heading.Text.Should().Be("No issues found");
            editor.Issues.CloseButton.Press();
            editor.IsShowingIssues.Should().BeFalse();
        });
    }

    [Fact]
    public Task SaveAndExport_Should_ReportFailures()
    {
        return WpfThread.RunAsync(() =>
        {
            var editor = Create();
            var dialogs = UseDialogs(editor, null);
            editor.Document!.Writer = (_, _) => throw new InvalidOperationException("disk full");
            editor.Selection.Select(_manifest);
            editor.Properties!.Label.Rows[0].Text = "changed";

            editor.Document.SaveCommand.Execute(null);
            dialogs.Errors.Should().Equal("The document couldn't be saved: disk full");

            editor.ExportCommand.Execute(null);
            dialogs.Exported.Should().Be(editor.Document.Serialize()).And.Contain("changed");
            editor.Document.HasChanges.Should().BeTrue("exporting isn't saving");
            return Task.CompletedTask;
        });
    }

    // Like the example in docs/Editor/Wpf/README.md.
    [Fact]
    public Task Xaml_Should_ConnectTheToolbarWithTheEditor()
    {
        return WpfThread.RunAsync(async () =>
        {
            var toolbar = (EditorToolbar)XamlReader.Parse("""
                <editor:EditorToolbar xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                      xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                      xmlns:editor="clr-namespace:IIIF.Manifests.Serializer.Editor.Wpf;assembly=IIIF.Manifest.Serializer.Net.Editor.Wpf"
                                      UndoCommand="{Binding Document.History.UndoCommand}"
                                      RedoCommand="{Binding Document.History.RedoCommand}"
                                      SaveCommand="{Binding Document.SaveCommand}"
                                      AddImageCommand="{Binding AddImageCommand, ElementName=Editor}"
                                      ValidateCommand="{Binding ValidateCommand, ElementName=Editor}"
                                      ExportCommand="{Binding ExportCommand, ElementName=Editor}">
                    <editor:ManifestEditor x:Name="Editor" Document="{Binding Document}" />
                </editor:EditorToolbar>
                """);
            var editor = (ManifestEditor)toolbar.Content;
            var images = new FakeImages();
            editor.Viewer.Connection = new ViewerConnection(new CanvasImageLoader(new TileSourceResolver(images)), images);
            var document = new EditorDocument(_manifest) { Writer = (_, _) => Task.CompletedTask };
            toolbar.DataContext = new { Document = document };
            using var window = await ShowAsync(editor, toolbar);

            editor.Document.Should().BeSameAs(document);
            toolbar.AddImageCommand.Should().BeSameAs(editor.AddImageCommand);
            var (undo, redo, save) = (GetButton(toolbar, "Undo"), GetButton(toolbar, "Redo"), GetButton(toolbar, "Save"));
            (undo.IsEnabled, redo.IsEnabled, save.IsEnabled).Should().Be((false, false, false));

            editor.Selection.Select(_manifest);
            editor.Properties!.Label.Rows[0].Text = "changed";
            (undo.IsEnabled, redo.IsEnabled, save.IsEnabled).Should().Be((true, false, true));

            undo.Press();
            _manifest.Label.Single().Value.Should().Be("Book");
            (undo.IsEnabled, redo.IsEnabled, save.IsEnabled).Should().Be((false, true, false));
            ApplicationCommands.Redo.Execute(null, undo);
            _manifest.Label.Single().Value.Should().Be("changed", "the shortcuts also work on the toolbar");

            toolbar.ClearValue(EditorToolbar.ExportCommandProperty);
            GetButton(toolbar, "Export").Visibility.Should().Be(Visibility.Collapsed);
            toolbar.Texts = new EditorToolbarTexts { Undo = "Rückgängig", Save = "Speichern" };
            (undo.ToolTip, save.Content).Should().Be(("Rückgängig", "Speichern"));
        });

        static Button GetButton(EditorToolbar toolbar, string name)
        {
            return (Button)toolbar.Template.FindName(name, toolbar);
        }
    }

    [Fact]
    public Task Editor_Should_BeCollectedAfterItsDocumentIsSetToNull()
    {
        return WpfThread.RunAsync(async () =>
        {
            var document = new EditorDocument(_manifest);
            var reference = await ShowAndCloseAsync(document);

            for (var i = 0; i < 20 && reference.IsAlive; i++)
            {
                await Task.Delay(50);
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            reference.IsAlive.Should().BeFalse();
            GC.KeepAlive(document);
        });

        async Task<WeakReference> ShowAndCloseAsync(EditorDocument document)
        {
            var editor = Create();
            editor.Document = document;
            using var window = await ShowAsync(editor);
            editor.Document = null;
            return new WeakReference(editor);
        }
    }

    private static FakeDialogs UseDialogs(ManifestEditor editor, string? choice)
    {
        var dialogs = new FakeDialogs(editor) { Choice = choice };
        editor.Dialogs = dialogs;
        return dialogs;
    }

    private sealed class FakeDialogs(FrameworkElement owner) : EditorDialogs(owner)
    {
        public string? Choice { get; set; }
        public string? Url { get; set; }
        public ImageFile? File { get; set; }
        public string? Exported { get; private set; }
        public List<string> Errors { get; } = [];

        public override Task<string?> ChooseAsync(string[] entries)
        {
            return Task.FromResult(Choice);
        }

        public override string? AskForUrl(string title, string message, string accept, string cancel)
        {
            return Url;
        }

        public override void ShowError(string title, string message)
        {
            Errors.Add($"{title}: {message}");
        }

        public override Task<ImageFile?> PickFileAsync(string title, string filter)
        {
            return Task.FromResult(File);
        }

        public override Task ExportAsync(string title, string fileName, string content)
        {
            Exported = content;
            return Task.CompletedTask;
        }
    }
}
