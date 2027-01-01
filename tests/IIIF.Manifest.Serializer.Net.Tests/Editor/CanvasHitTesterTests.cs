using System.Linq;
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Nodes.Contents.Textual.Resource;
using IIIF.Manifests.Serializer.Shared.Selectors;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Tests.Editor;

public class CanvasHitTesterTests
{
    private static Canvas CreateCanvas(string id, int width = 100, int height = 200)
    {
        return new Canvas(id, new Label(id), height, width);
    }

    private static Annotation Image(string id, string target)
    {
        return new Annotation(id, new ImageResource(id + ".jpg", "image/jpeg"), target);
    }

    private static Annotation Comment(string id, AnnotationTarget target)
    {
        return new Annotation(id, new TextualBody("text"), target).SetMotivation("commenting");
    }

    private static CanvasView Show(Behavior? behavior, params Canvas[] canvases)
    {
        var manifest = new Manifest("m", new Label("m")).SetItems(canvases);
        if (behavior is not null) manifest.AddBehavior(behavior);
        return new CanvasNavigator(manifest).CurrentView!;
    }

    private static string[] HitIds(CanvasView view, double x, double y, double tolerance = 0)
    {
        return view.HitTest(new ContentPoint(x, y), tolerance).Select(hit => hit.Item.Id).ToArray();
    }

    [Fact]
    public void HitTest_Should_ReturnPaintedImages_TopmostFirst_ThenTheCanvas()
    {
        var canvas = CreateCanvas("c")
            .AddAnnotation(Image("back", "c"))
            .AddAnnotation(Image("front", "c#xywh=10,20,30,40"));
        var view = Show(null, canvas);

        HitIds(view, 15, 25).Should().Equal("front", "back", "c");
        HitIds(view, 50, 100).Should().Equal("back", "c");
        HitIds(view, 100, 100).Should().BeEmpty();

        var hit = view.HitTest(new ContentPoint(15, 25))[0];
        hit.Canvas.Should().BeSameAs(canvas);
        hit.Page.Should().BeSameAs(canvas.Items.Single());
        hit.Region.Should().Be(new ContentRegion(10, 20, 30, 40));
        hit.Position.Should().Be(new ContentPoint(15, 25));
    }

    [Fact]
    public void HitTest_Should_PutAnnotationsOnPartsAboveImages_AndThoseOnTheWholeCanvasBelow()
    {
        var page = new AnnotationPage("comments")
            .AddItem(Comment("part", new AnnotationTarget("c").SetSelector(FragmentSelector.ForRegion(0, 0, 50, 50))))
            .AddItem(Comment("whole", "c"))
            .AddItem(Comment("elsewhere", "other#xywh=0,0,50,50"))
            .AddItem(Comment("shape", new AnnotationTarget("c").SetSelector(new SvgSelector("<svg/>"))));
        var view = Show(null, CreateCanvas("c").AddAnnotation(Image("image", "c")).AddAnnotationPageReference(page));

        HitIds(view, 10, 10).Should().Equal("part", "image", "whole", "c");
        HitIds(view, 60, 60).Should().Equal("image", "whole", "c");
    }

    [Fact]
    public void HitTest_Should_ConsiderAllTargets()
    {
        var annotation = Comment("a", "c#xywh=0,0,10,10").AddTarget("c#xywh=50,50,10,10");
        var view = Show(null, CreateCanvas("c").AddAnnotationPageReference(new AnnotationPage("p").AddItem(annotation)));

        view.HitTest(new ContentPoint(55, 55))[0].Region.Should().Be(new ContentRegion(50, 50, 10, 10));
        HitIds(view, 30, 30).Should().Equal("c");
    }

    [Fact]
    public void HitTest_Should_FindPointAnnotationsWithinTheTolerance()
    {
        var target = new AnnotationTarget("big").SetSelector(PointSelector.ForSpatialPoint(100, 100));
        var big = CreateCanvas("big", 200, 400).AddAnnotationPageReference(new AnnotationPage("p").AddItem(Comment("pin", target)));
        // The first page alone, then a spread of two canvases, which are both scaled to the larger height.
        var view = new CanvasNavigator(new Manifest("m", new Label("m")).SetItems([CreateCanvas("cover"), CreateCanvas("small", 200, 800), big]).AddBehavior(Behavior.Paged)).Views[1];

        // "big" starts at x = 200 and is shown at twice its size.
        HitIds(view, 400, 200).Should().Equal("pin", "big");
        HitIds(view, 410, 200, 9).Should().Equal("big");
        HitIds(view, 410, 200, 11).Should().Equal("pin", "big");
    }

    [Fact]
    public void HitTest_Should_ConvertToTheCanvasUnderThePoint()
    {
        var view = new CanvasNavigator(new Manifest("m", new Label("m")).SetItems([CreateCanvas("cover"), CreateCanvas("left"), CreateCanvas("right", 50, 100)]).AddBehavior(Behavior.Paged)).Views[1];

        view.HitTest(new ContentPoint(99, 10)).Single().Canvas.Id.Should().Be("left");
        var hit = view.HitTest(new ContentPoint(100, 10)).Single();
        hit.Canvas.Id.Should().Be("right");
        hit.Position.Should().Be(new ContentPoint(0, 5));
    }
}
