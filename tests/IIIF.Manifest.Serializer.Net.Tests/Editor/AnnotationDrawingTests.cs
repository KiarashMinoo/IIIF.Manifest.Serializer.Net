using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Nodes.Contents.Textual.Resource;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Shared.Selectors;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Tests.Editor;

public class AnnotationDrawingTests
{
    private const string Text = "یادداشت";

    // Two facing pages of 1000 x 1000 units, each 200 x 200 pixels on screen.
    private EditorDocument _document;
    private readonly AnnotationDrawing _drawing;
    private readonly IInteractiveOverlay _overlay;
    private Func<CanvasTarget, Task<string?>> _askForText = _ => Task.FromResult<string?>(Text);

    public AnnotationDrawingTests()
    {
        // Otherwise, xunit would continue after the question on another thread.
        SynchronizationContext.SetSynchronizationContext(null);
        _document = Open(CreateJson());
        _overlay = _drawing = new AnnotationDrawing(() => _document, x => _askForText(x));
    }

    private Canvas Left => GetCanvas(1);

    [Fact]
    public void Rectangle_Should_BecomeACommentThatCanBeUndone()
    {
        var before = _document.Serialize();
        CanvasTarget? asked = null;
        _askForText = x =>
        {
            asked = x;
            return Task.FromResult<string?>($" {Text}\n");
        };
        _drawing.Tool = AnnotationTool.Rectangle;

        // From the lower right to the upper left, and out of the page.
        Drag(100, 80, 20, -10).Should().BeTrue();

        asked.Should().Be(new CanvasTarget(Left.Id, new ContentRegion(100, 0, 400, 400)));
        var annotation = GetAnnotations(Left).Should().ContainSingle().Subject;
        annotation.Target.SourceId.Should().Be($"{Left.Id}#xywh=100,0,400,400");
        annotation.Motivations.Should().Equal("commenting");
        annotation.GetText().Should().Be(Text);
        _document.HasChanges.Should().BeTrue();

        _document.History.Undo();
        _document.HasChanges.Should().BeFalse();
        _document.Serialize().Should().Be(before);
        Left.Annotations.Should().BeEmpty("the page was part of the step");

        _document.History.Redo();
        GetAnnotations(Left).Should().ContainSingle().Which.Should().BeSameAs(annotation);
        _document.HasChanges.Should().BeTrue();
    }

    [Fact]
    public void Polygon_Should_BeTheSame_AfterSavingAndOpening()
    {
        _drawing.Tool = AnnotationTool.Polygon;
        Click(20, 20);
        Click(120, 20);
        Click(20, 120);
        GetAnnotations(Left).Should().BeEmpty();
        Click(23, 18);

        _document = Open(_document.Serialize());

        var annotation = GetAnnotations(Left).Should().ContainSingle().Subject;
        annotation.GetText().Should().Be(Text);
        annotation.Target.SourceId.Should().Be(Left.Id);
        annotation.Target.Selectors.OfType<FragmentSelector>().Single().Value.Should().Be("xywh=100,100,500,500");
        annotation.Target.Selectors.OfType<SvgSelector>().Single().Value.Should().Contain("M100,100 L600,100 L100,600 Z");

        var view = CreateContext().View;
        new AnnotationOverlay().HitTest(view, new ContentPoint(200, 200)).Should().Equal(annotation);
        new AnnotationOverlay().HitTest(view, new ContentPoint(550, 550)).Should().BeEmpty("that corner isn't part of the triangle");
        view.HitTest(new ContentPoint(200, 200))[0].Item.Should().BeSameAs(annotation, "the editor can select it");
    }

    [Fact]
    public void DoubleClick_Should_FinishThePolygon()
    {
        _drawing.Tool = AnnotationTool.Polygon;
        Click(20, 20);
        Click(20, 20);
        Click(120, 20);
        Click(120, 20);
        GetAnnotations(Left).Should().BeEmpty("two corners aren't enough");
        _drawing.CanFinish.Should().BeFalse();

        Click(180, 21);
        Click(20, 120);
        _drawing.CanFinish.Should().BeTrue();
        Click(20, 120);

        GetAnnotations(Left).Should().ContainSingle();
        _drawing.CanFinish.Should().BeFalse();
    }

    [Fact]
    public void Polygon_Should_NeedAnArea()
    {
        _drawing.Tool = AnnotationTool.Polygon;
        Click(20, 20);
        Click(60, 60);
        Click(100, 100);

        _drawing.CanFinish.Should().BeFalse();
        _drawing.Finish();
        GetAnnotations(Left).Should().BeEmpty();
    }

    [Fact]
    public void Corners_Should_Stay_WhenTheUserZoomsInBetween()
    {
        _drawing.Tool = AnnotationTool.Polygon;
        Click(20, 20);
        _overlay.BeginDrag(CreateContext(), 60, 60);
        _overlay.Drag(CreateContext(), 70, 70);
        _overlay.CancelDrag();
        _overlay.EndDrag(CreateContext(), 70, 70);

        var zoomed = CreateContext(0.4);
        Click(240, 40, zoomed);
        Click(40, 240, zoomed);
        _drawing.Finish();

        GetAnnotations(Left).Single().Target.Selectors.OfType<SvgSelector>().Single().Value.Should().Contain("M100,100 L600,100 L100,600 Z");
    }

    [Fact]
    public void Polygon_Should_StayOnItsPage_AndStartAgainOnAnother()
    {
        _drawing.Tool = AnnotationTool.Polygon;
        Click(100, 20);
        Click(300, 20);
        Click(100, 120);
        _drawing.Finish();
        GetAnnotations(Left).Single().Target.Selectors.OfType<FragmentSelector>().Single().Value.Should().Be("xywh=500,100,500,500");

        Click(20, 20);
        var other = CreateContext(canvas: 0);
        Click(20, 20, other);
        Click(120, 20, other);
        Click(20, 120, other);
        _drawing.Finish();

        GetAnnotations(Left).Should().ContainSingle();
        GetAnnotations(GetCanvas(0)).Should().ContainSingle();
    }

    [Fact]
    public void Corners_Should_BeTakenBack()
    {
        var changes = 0;
        _drawing.Changed += (_, _) => changes++;
        _drawing.RemoveLastCorner().Should().BeFalse();
        _drawing.Tool = AnnotationTool.Polygon;
        Click(20, 20);
        Click(120, 20);
        Click(20, 120);

        _drawing.RemoveLastCorner().Should().BeTrue();
        _drawing.CanFinish.Should().BeFalse();
        Click(20, 120);
        _drawing.CanFinish.Should().BeTrue();

        _drawing.Cancel();
        _drawing.CanFinish.Should().BeFalse();
        _drawing.RemoveLastCorner().Should().BeFalse();
        changes.Should().Be(3);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void Shape_Should_BeDropped_WithoutAText(string? text)
    {
        _askForText = _ => Task.FromResult(text);
        _drawing.Tool = AnnotationTool.Rectangle;

        Drag(20, 20, 100, 100);

        _document.HasChanges.Should().BeFalse();
        _document.History.CanUndo.Should().BeFalse();
        using var bitmap = Paint();
        bitmap.GetPixel(60, 60).Should().Be(SKColors.Red);
    }

    [Fact]
    public void Shape_Should_StayVisible_WhileTheUserEntersTheText()
    {
        var text = new TaskCompletionSource<string?>();
        _askForText = _ => text.Task;
        _drawing.Tool = AnnotationTool.Rectangle;

        Drag(20, 20, 100, 100);

        using var bitmap = Paint();
        bitmap.GetPixel(60, 60).Should().NotBe(SKColors.Red);
        bitmap.GetPixel(150, 60).Should().Be(SKColors.Red);
        Drag(120, 120, 180, 180).Should().BeFalse("one question at a time");

        text.SetResult(Text);
        GetAnnotations(Left).Should().ContainSingle();
        using var after = Paint();
        after.GetPixel(60, 60).Should().Be(SKColors.Red);
    }

    [Fact]
    public void Shape_Should_BeDropped_WhenItsPageIsGoneMeanwhile()
    {
        var text = new TaskCompletionSource<string?>();
        _askForText = _ => text.Task;
        _drawing.Tool = AnnotationTool.Rectangle;
        var canvas = Left;

        Drag(20, 20, 100, 100);
        _document.History.Execute(EditCommands.Remove(_document.Resource, canvas));
        text.SetResult(Text);
        canvas.Annotations.Should().BeEmpty();

        _document.History.Undo();
        text = new TaskCompletionSource<string?>();
        Drag(20, 20, 100, 100);
        var old = _document;
        _document = Open(CreateJson());
        text.SetResult(Text);
        old.HasChanges.Should().BeFalse();
        _document.HasChanges.Should().BeFalse();
    }

    [Fact]
    public void Comments_Should_ShareAPage_ButNotWithOtherAnnotations()
    {
        var words = new AnnotationPage("https://example.org/words").AddItem(new Annotation("https://example.org/word", new TextualBody("word"), "https://example.org/1#xywh=1,1,9,9").SetMotivation("supplementing"));
        _document = Open(CreateJson(words, new AnnotationPage("https://example.org/external")));
        var before = _document.Serialize();
        _drawing.Tool = AnnotationTool.Rectangle;

        Drag(20, 20, 100, 100);
        Drag(20, 120, 100, 180);

        Left.Annotations.Select(x => x.Items.Count).Should().Equal(1, 0, 2);
        GetAnnotations(Left).Select(x => x.Id).Should().OnlyHaveUniqueItems();

        _document.History.Undo();
        _document.History.Undo();
        _document.HasChanges.Should().BeFalse();
        _document.Serialize().Should().Be(before);
    }

    [Fact]
    public void Drag_Should_MoveTheContent_WithoutAToolOrDocument()
    {
        Drag(20, 20, 100, 100).Should().BeFalse();

        var drawing = new AnnotationDrawing(() => null, _ => Task.FromResult<string?>(Text)) { Tool = AnnotationTool.Rectangle };
        ((IInteractiveOverlay)drawing).BeginDrag(CreateContext(), 20, 20).Should().BeFalse();
    }

    [Fact]
    public void Document_Should_OnlyBeDrawnOn_IfItCanKeepAnnotations()
    {
        _document.Version = IiifPresentationVersion.V2_1;
        _drawing.Tool = AnnotationTool.Rectangle;
        _drawing.CanDraw.Should().BeFalse();
        Drag(20, 20, 100, 100).Should().BeFalse("2.x would lose the text");

        _document.Version = IiifPresentationVersion.V3_0;
        _drawing.CanDraw.Should().BeTrue();
        Drag(20, 20, 100, 100).Should().BeTrue();
    }

    [Fact]
    public void Click_Should_NotBeARectangle()
    {
        _drawing.Tool = AnnotationTool.Rectangle;
        Drag(20, 20, 22, 21);
        Drag(20, 20, 100, 20);

        _document.HasChanges.Should().BeFalse();
    }

    [Fact]
    public void Paint_Should_ShowTheCornersSoFar()
    {
        _drawing.Tool = AnnotationTool.Polygon;
        Click(20, 20);
        Click(120, 20);
        _overlay.BeginDrag(CreateContext(), 120, 120);

        using var bitmap = Paint();
        foreach (var (x, y) in new[] { (20, 20), (70, 20), (120, 70), (120, 120) }) bitmap.GetPixel(x, y).Should().Be(_drawing.Color);
        bitmap.GetPixel(20, 70).Should().Be(SKColors.Red, "the polygon is still open");
    }

    private bool Drag(double fromX, double fromY, double toX, double toY, OverlayContext? context = null)
    {
        context ??= CreateContext();
        if (!_overlay.BeginDrag(context, fromX, fromY)) return false;

        _overlay.Drag(context, toX, toY);
        _overlay.EndDrag(context, toX, toY);
        return true;
    }

    private void Click(double x, double y, OverlayContext? context = null)
    {
        Drag(x, y, x, y, context).Should().BeTrue();
    }

    private SKBitmap Paint()
    {
        var bitmap = new SKBitmap(400, 200);
        using var surface = new SKCanvas(bitmap);
        surface.Clear(SKColors.Red);
        _drawing.Paint(surface, CreateContext());
        return bitmap;
    }

    private Canvas GetCanvas(int index)
    {
        return _document.Resource.Should().BeOfType<Manifest>().Subject.Items.OfType<Canvas>().ElementAt(index);
    }

    private static List<Annotation> GetAnnotations(Canvas canvas)
    {
        return canvas.Annotations.SelectMany(x => x.Items).OfType<Annotation>().ToList();
    }

    // A new one each time, like after every change in the editor.
    private OverlayContext CreateContext(double scale = 0.2, int canvas = 1)
    {
        var navigator = new CanvasNavigator((Manifest)_document.Resource);
        navigator.GoTo(canvas);
        return new OverlayContext(navigator.CurrentView!, new Viewport(0, 0, scale, 400, 200), 1);
    }

    private static EditorDocument Open(string json)
    {
        return new EditorDocument(IiifSerializer.DeserializeManifest(json));
    }

    private static string CreateJson(params AnnotationPage[] pages)
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book")).AddBehavior(new Behavior("paged"));
        for (var i = 0; i < 3; i++)
        {
            var canvas = new Canvas($"https://example.org/{i}", new Label($"{i}"), 1000, 1000);
            canvas.AddAnnotation(new Annotation($"https://example.org/{i}/image", new ImageResource($"https://example.org/{i}.jpg", "image/jpeg").SetHeight(1000).SetWidth(1000), canvas.Id));
            if (i == 1)
                foreach (var page in pages) canvas.AddAnnotationPageReference(page);
            manifest.AddItem(canvas);
        }

        return IiifSerializer.Serialize(manifest);
    }
}
