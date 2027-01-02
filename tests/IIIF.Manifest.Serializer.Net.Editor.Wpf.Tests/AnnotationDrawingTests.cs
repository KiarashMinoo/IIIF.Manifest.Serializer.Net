using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;
using IIIF.Manifests.Serializer.Viewer.Tests;
using IIIF.Manifests.Serializer.Viewer.Wpf;
using IIIF.Manifests.Serializer.Viewer.Wpf.Tests;
using Xunit;
using Canvas = IIIF.Manifests.Serializer.Nodes.Canvas;

namespace IIIF.Manifests.Serializer.Editor.Wpf.Tests;

public class AnnotationDrawingTests
{
    private static void Drag(IiifManifestViewer viewer, double fromX, double fromY, double toX, double toY)
    {
        viewer.BeginDrag(new Point(viewer.ActualWidth * fromX, viewer.ActualHeight * fromY), TimeSpan.Zero);
        viewer.Drag(new Point(viewer.ActualWidth * toX, viewer.ActualHeight * toY), TimeSpan.FromMilliseconds(40));
        viewer.EndDrag(TimeSpan.FromMilliseconds(50));
    }

    [Theory]
    [InlineData(AnnotationTool.Rectangle)]
    [InlineData(AnnotationTool.Polygon)]
    public Task Shape_Should_BeDrawnSelectedAndUndone(AnnotationTool tool)
    {
        return WpfThread.RunAsync(async () =>
        {
            var manifest = FakeImages.CreateManifest(1);
            manifest.AcceptChanges();
            var images = new FakeImages();
            var editor = new ManifestEditor { Document = new EditorDocument(manifest) };
            var viewer = editor.Viewer;
            viewer.Connection = new ViewerConnection(new CanvasImageLoader(new TileSourceResolver(images)), images);
            var drawing = new AnnotationDrawing(() => editor.Document, _ => Task.FromResult<string?>("یادداشت")) { Tool = tool };
            drawing.Changed += (_, _) => viewer.Overlays[viewer.Overlays.IndexOf(drawing)] = drawing;
            viewer.Overlays.Add(new AnnotationOverlay());
            viewer.Overlays.Add(drawing);
            using var window = await ViewerWindow.ShowAsync(viewer, editor, 1200, 500);
            var viewport = viewer.Viewport;
            (await GetColorAsync()).Should().Be(Colors.Red);

            if (tool == AnnotationTool.Rectangle)
                Drag(viewer, 0.4, 0.4, 0.6, 0.6);
            else
                foreach (var (x, y) in new[] { (0.4, 0.4), (0.6, 0.4), (0.5, 0.7), (0.4, 0.4) }) Drag(viewer, x, y, x, y);

            viewer.Viewport.Should().Be(viewport, "the page didn't move");
            var annotation = manifest.Items.OfType<Canvas>().Single().Annotations.Single().Items.OfType<Annotation>().Single();
            annotation.GetText().Should().Be("یادداشت");
            editor.Document!.HasChanges.Should().BeTrue();
            editor.Selection.Items.Should().BeEmpty();
            (await GetColorAsync()).Should().NotBe(Colors.Red);

            editor.Document.History.Undo();
            (await GetColorAsync()).Should().Be(Colors.Red);
            editor.Document.HasChanges.Should().BeFalse();
            editor.Document.History.Redo();
            (await GetColorAsync()).Should().NotBe(Colors.Red, "the overlays are drawn again although nothing is selected");

            drawing.Tool = AnnotationTool.None;
            Drag(viewer, 0.5, 0.5, 0.5, 0.5);
            editor.Selection.Current.Should().BeSameAs(annotation);

            async Task<Color> GetColorAsync()
            {
                await window.WaitUntilIdleAsync();
                var point = viewer.TranslatePoint(new Point(viewer.ActualWidth / 2, viewer.ActualHeight / 2), editor);
                return window.GetColor(point.X / editor.ActualWidth, point.Y / editor.ActualHeight);
            }
        });
    }
}
