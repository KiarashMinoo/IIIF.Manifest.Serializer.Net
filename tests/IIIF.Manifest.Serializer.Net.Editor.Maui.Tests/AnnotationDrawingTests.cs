using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Shared.Selectors;
using IIIF.Manifests.Serializer.Viewer.Maui.Tests;
using IIIF.Manifests.Serializer.Viewer.Tests;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using Xunit;
using Canvas = IIIF.Manifests.Serializer.Nodes.Canvas;

namespace IIIF.Manifests.Serializer.Editor.Maui.Tests;

public class AnnotationDrawingTests
{
    [Fact]
    public Task Polygon_Should_BeDrawnWithAFinger_WithZoomingInBetween()
    {
        return UiThread.RunAsync(async () =>
        {
            var manifest = FakeImages.CreateManifest(1);
            manifest.AcceptChanges();
            var editor = new ManifestEditor { Document = new EditorDocument(manifest) };
            var viewer = editor.Viewer;
            viewer.Connection = Screen.CreateConnection(new FakeImages());
            var drawing = new AnnotationDrawing(() => editor.Document, _ => Task.FromResult<string?>("یادداشت")) { Tool = AnnotationTool.Polygon, Tolerance = 24 };
            viewer.Overlays.Add(new AnnotationOverlay());
            viewer.Overlays.Add(drawing);
            using var screen = await Screen.ShowAsync(viewer);
            var canvas = manifest.Items.OfType<Canvas>().Single();

            Tap(100, 100);
            Tap(900, 100);

            var before = viewer.Viewport;
            screen.Touch(SKTouchAction.Pressed, 150, 150, 0, 1);
            screen.Touch(SKTouchAction.Pressed, 250, 150, 10, 2);
            screen.Touch(SKTouchAction.Moved, 140, 150, 20, 1);
            screen.Touch(SKTouchAction.Moved, 260, 150, 30, 2);
            screen.Touch(SKTouchAction.Released, 140, 150, 40, 1, inContact: false);
            screen.Touch(SKTouchAction.Released, 260, 150, 50, 2, inContact: false);
            viewer.Viewport.Scale.Should().BeGreaterThan(before.Scale);

            Tap(500, 800);
            drawing.CanFinish.Should().BeTrue("zooming added no corner");
            var first = (X: (100 - viewer.Viewport.X) * viewer.Viewport.Scale, Y: (100 - viewer.Viewport.Y) * viewer.Viewport.Scale);
            screen.Tap(first.X + 14, first.Y + 14);

            var annotation = canvas.Annotations.Single().Items.OfType<Annotation>().Single();
            annotation.Target.Selectors.OfType<SvgSelector>().Single().Value.Should().Contain("M100,100 L900,100 L500,800 Z");
            await screen.WaitUntilIdleAsync();
            screen.GetColor(0.5, 0.5).Should().NotBe(SKColors.Red);

            editor.Document!.History.Undo();
            editor.Document.HasChanges.Should().BeFalse();
            await screen.WaitUntilIdleAsync();
            screen.GetColor(0.5, 0.5).Should().Be(SKColors.Red);

            void Tap(double x, double y)
            {
                var viewport = viewer.Viewport;
                screen.Tap((x - viewport.X) * viewport.Scale, (y - viewport.Y) * viewport.Scale);
            }
        });
    }

    [Fact]
    public Task Rectangle_Should_BeDrawnWithAFinger()
    {
        return UiThread.RunAsync(async () =>
        {
            var manifest = FakeImages.CreateManifest(1);
            var editor = new ManifestEditor { Document = new EditorDocument(manifest) };
            editor.Viewer.Connection = Screen.CreateConnection(new FakeImages());
            editor.Viewer.Overlays.Add(new AnnotationDrawing(() => editor.Document, _ => Task.FromResult<string?>("text")) { Tool = AnnotationTool.Rectangle });
            using var screen = await Screen.ShowAsync(editor.Viewer);

            // The page is 300 x 300 pixels, in the middle of 400 x 300.
            screen.Swipe(80, 30, 200, 150);

            var canvas = manifest.Items.OfType<Canvas>().Single();
            canvas.Annotations.Single().Items.OfType<Annotation>().Single().Target.SourceId.Should().Be($"{canvas.Id}#xywh=100,100,400,400");
        });
    }
}
