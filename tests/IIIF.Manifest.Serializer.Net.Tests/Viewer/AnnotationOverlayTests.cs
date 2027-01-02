using System;
using System.Linq;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Choice;
using IIIF.Manifests.Serializer.Nodes.Contents.Textual.Resource;
using IIIF.Manifests.Serializer.Shared.Content.Resources;
using IIIF.Manifests.Serializer.Shared.Selectors;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Tests.Viewer;

public class AnnotationOverlayTests
{
    private const string CanvasId = "https://example.org/canvas";

    private static readonly SKColor Background = SKColors.White;

    // Each shape covers (150, 150) and not (350, 350).
    public static TheoryData<AnnotationTarget> Shapes =>
    [
        new AnnotationTarget(CanvasId).SetSelector(FragmentSelector.ForRegion(100, 100, 100, 100)),
        new AnnotationTarget(CanvasId).SetSelector(new FragmentSelector("xywh=percent:25,25,25,25")),
        new AnnotationTarget(CanvasId).SetSelector(new FragmentSelector("t=1&xywh=pixel:100,100,100,100")),
        new AnnotationTarget($"{CanvasId}#xywh=100,100,100,100"),
        Svg("<svg xmlns='http://www.w3.org/2000/svg'><path d='M100,100 L200,100 L200,200 L100,200 z'/></svg>"),
        Svg("<svg><g><polygon points='100,100 200,100 200,200 100,200'/></g></svg>"),
        Svg("<svg><rect x='100' y='100px' width='100' height='100'/></svg>"),
        Svg("<svg><circle cx='150' cy='150' r='50'/></svg>"),
        Svg("<svg><ellipse cx='150' cy='150' rx='50' ry='40'/></svg>"),
        Svg("<svg viewBox='0 0 800 800'><rect x='200' y='200' width='200' height='200'/></svg>")
    ];

    public static TheoryData<AnnotationTarget> WithoutPlace =>
    [
        new AnnotationTarget(CanvasId),
        new AnnotationTarget("https://example.org/other#xywh=100,100,100,100"),
        new AnnotationTarget($"{CanvasId}#xywh=100,100,0,100"),
        new AnnotationTarget($"{CanvasId}#xywh=100,a,100,100"),
        new AnnotationTarget($"{CanvasId}#t=10"),
        new AnnotationTarget(CanvasId).SetSelector(PointSelector.ForTemporalPoint(3)),
        Svg("not svg"),
        Svg("<svg/>"),
        Svg("<svg><path d='nonsense'/></svg>"),
        Svg("<svg><rect transform='rotate(45)' x='100' y='100' width='100' height='100'/></svg>"),
        Svg("<!DOCTYPE svg [<!ENTITY a 'b'>]><svg><rect x='100' y='100' width='100' height='100'/></svg>")
    ];

    [Theory]
    [MemberData(nameof(Shapes))]
    public void PaintAndHitTest_Shape_AreWhereTheTargetIs(AnnotationTarget target)
    {
        var annotation = Comment("1", target);
        var context = CreateContext(1, annotation);
        var overlay = new AnnotationOverlay();

        using var bitmap = Paint(overlay, context);

        bitmap.GetPixel(150, 150).Should().NotBe(Background);
        bitmap.GetPixel(350, 350).Should().Be(Background);
        overlay.HitTest(context.View, new ContentPoint(150, 150)).Should().Equal(annotation);
        overlay.HitTest(context.View, new ContentPoint(350, 350)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("<svg><circle cx='150' cy='150' r='50'/></svg>", false)]
    [InlineData("not svg", true)]
    public void HitTest_RectangleAndOutline_PrefersAnOutlineThatCanBeRead(string svg, bool cornerIsHit)
    {
        var context = CreateContext(1, Comment("1", Region(100, 100, 100, 100).AddSelector(new SvgSelector(svg))));
        var overlay = new AnnotationOverlay();

        overlay.HitTest(context.View, new ContentPoint(150, 150)).Should().ContainSingle();
        overlay.HitTest(context.View, new ContentPoint(102, 102)).Any().Should().Be(cornerIsHit);
    }

    [Theory]
    [MemberData(nameof(WithoutPlace))]
    public void Paint_TargetWithoutPlaceOnTheCanvas_DrawsNothing(AnnotationTarget target)
    {
        var context = CreateContext(1, Comment("1", target));
        var overlay = new AnnotationOverlay();

        using var bitmap = Paint(overlay, context);

        bitmap.Pixels.Should().OnlyContain(x => x == Background);
        overlay.HitTest(context.View, new ContentPoint(150, 150)).Should().BeEmpty();
    }

    [Fact]
    public void Paint_Zoomed_KeepsTheWidthOfTheOutline()
    {
        var context = CreateContext(3, Comment("1", Region(20, 20, 50, 50)));

        using var bitmap = Paint(new AnnotationOverlay { FillOpacity = 0 }, context);

        // The left edge is at 60, and two pixels wide.
        bitmap.GetPixel(60, 120).Should().Be(new AnnotationOverlay().Color);
        bitmap.GetPixel(64, 120).Should().Be(Background);
        bitmap.GetPixel(56, 120).Should().Be(Background);
    }

    [Fact]
    public void HitTest_PointOrLine_NeedsTolerance()
    {
        var point = Comment("1", new AnnotationTarget(CanvasId).SetSelector(PointSelector.ForSpatialPoint(100, 100)));
        var line = Comment("2", Svg("<svg><polyline fill='none' points='200,300 300,300'/></svg>"));
        var view = CreateContext(1, point, line).View;
        var overlay = new AnnotationOverlay();

        overlay.HitTest(view, new ContentPoint(103, 104), 5).Should().Equal(point);
        overlay.HitTest(view, new ContentPoint(103, 104), 4).Should().BeEmpty();
        overlay.HitTest(view, new ContentPoint(250, 304), 5).Should().Equal(line);
        overlay.HitTest(view, new ContentPoint(250, 304), 3).Should().BeEmpty();
    }

    [Fact]
    public void HitTest_Overlapping_FindsTheSmallestFirst()
    {
        var word = Comment("word", Region(110, 110, 50, 20));
        var line = Comment("line", Region(100, 100, 200, 40));

        new AnnotationOverlay().HitTest(CreateContext(1, word, line).View, new ContentPoint(120, 120)).Should().Equal(word, line);
    }

    [Fact]
    public void Filter_Should_HideAnnotations()
    {
        var tag = Comment("1", Region(100, 100, 100, 100)).SetMotivation("tagging");
        var context = CreateContext(1, tag);
        var overlay = new AnnotationOverlay { Filter = x => x.Motivations.Contains("commenting") };

        using var bitmap = Paint(overlay, context);

        bitmap.Pixels.Should().OnlyContain(x => x == Background);
        overlay.HitTest(context.View, new ContentPoint(150, 150)).Should().BeEmpty();
    }

    [Fact]
    public void Selected_Should_HaveItsOwnColor()
    {
        var annotation = Comment("1", Region(100, 100, 100, 100));

        using var bitmap = Paint(new AnnotationOverlay { Selected = annotation }, CreateContext(1, annotation));

        bitmap.GetPixel(100, 150).Should().Be(new AnnotationOverlay().SelectedColor);
    }

    [Fact]
    public void Refresh_AfterAddingAnAnnotation_ShowsIt()
    {
        var context = CreateContext(1, Comment("1", Region(300, 300, 50, 50)));
        var overlay = new AnnotationOverlay();
        overlay.HitTest(context.View, new ContentPoint(150, 150)).Should().BeEmpty();
        var added = Comment("2", Region(100, 100, 100, 100));
        context.View.Canvases[0].Canvas.AddAnnotationPageReference(new AnnotationPage("https://example.org/page2").AddItem(added));

        overlay.Refresh();

        overlay.HitTest(context.View, new ContentPoint(150, 150)).Should().Equal(added);
    }

    [Fact]
    public void HitTest_InvalidArguments_Throws()
    {
        var overlay = new AnnotationOverlay();

        overlay.Invoking(x => x.HitTest(null!, default)).Should().Throw<ArgumentNullException>();
        overlay.Invoking(x => x.HitTest(CreateContext(1).View, default, -1)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void GetText_Should_ReturnPlainTextOfAllBodies()
    {
        var annotation = new Annotation("https://example.org/a", new TextualBody("<p>Ships &amp; <b>boats</b></p><p>at sea</p>").SetFormat("text/html"), CanvasId)
            .AddBody(new TextualBody("x < y").SetFormat("text/plain"))
            .AddBody(new SpecificResource(new TextualBody("کشتی")))
            .AddBody(new Choice([new TextualBody("first"), new TextualBody("second")]))
            .AddBody(new BaseResource("https://example.org/link", "Text"));

        annotation.GetText().Should().Be("Ships & boats\nat sea\nx < y\nکشتی\nfirst");
    }

    private static Annotation Comment(string id, AnnotationTarget target)
    {
        return new Annotation($"https://example.org/annotation/{id}", new TextualBody(id), target).SetMotivation("commenting");
    }

    private static AnnotationTarget Region(int x, int y, int width, int height)
    {
        return new AnnotationTarget(CanvasId).SetSelector(FragmentSelector.ForRegion(x, y, width, height));
    }

    private static AnnotationTarget Svg(string svg)
    {
        return new AnnotationTarget(CanvasId).SetSelector(new SvgSelector(svg));
    }

    private static SKBitmap Paint(AnnotationOverlay overlay, OverlayContext context)
    {
        var bitmap = new SKBitmap(400, 400);
        using var surface = new SKCanvas(bitmap);
        surface.Clear(Background);
        overlay.Paint(surface, context);
        return bitmap;
    }

    private static OverlayContext CreateContext(double zoom, params Annotation[] annotations)
    {
        var page = new AnnotationPage("https://example.org/page");
        foreach (var annotation in annotations) page.AddItem(annotation);

        var canvas = new Canvas(CanvasId, new Label("1"), 400, 400).AddAnnotationPageReference(page);
        var manifest = new Manifest("https://example.org/manifest", new Label("Book")).AddItem(canvas);
        return new OverlayContext(new CanvasNavigator(manifest).CurrentView!, new Viewport(0, 0, zoom, 400, 400), 1);
    }
}
