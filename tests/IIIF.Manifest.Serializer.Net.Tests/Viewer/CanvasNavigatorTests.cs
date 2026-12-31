using System.Collections.Generic;
using System.Linq;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Tests.Viewer;

public class CanvasNavigatorTests
{
    // Canvases are named after their position; a behavior can follow the name, e.g. "3:non-paged".
    private static Manifest CreateManifest(string? behavior, params string[] canvases)
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("m"));
        if (behavior is not null) manifest.AddBehavior(new Behavior(behavior));

        foreach (var parts in canvases.Select(x => x.Split(':')))
        {
            var canvas = CreateCanvas(parts[0], 100, 200);
            if (parts.Length > 1) canvas.AddBehavior(new Behavior(parts[1]));
            manifest.AddItem(canvas);
        }

        return manifest;
    }

    private static Canvas CreateCanvas(string name, int width, int height)
    {
        return new Canvas(Id(name), new Label(name), height, width);
    }

    private static string Id(string name)
    {
        return $"https://example.org/canvas/{name}";
    }

    private static string Describe(IEnumerable<CanvasPlacement> canvases)
    {
        return string.Join("+", canvases.Select(x => x.Canvas.Id.Split('/')[^1]));
    }

    private static IEnumerable<string> Describe(CanvasNavigator navigator)
    {
        return navigator.Views.Select(x => Describe(x.Canvases));
    }

    [Theory]
    [InlineData(null, CanvasLayoutMode.Individuals)]
    [InlineData("individuals", CanvasLayoutMode.Individuals)]
    [InlineData("unordered", CanvasLayoutMode.Individuals)]
    [InlineData("paged", CanvasLayoutMode.Paged)]
    [InlineData("continuous", CanvasLayoutMode.Continuous)]
    public void LayoutMode_Should_FollowTheManifestBehavior(string? behavior, CanvasLayoutMode expected)
    {
        new CanvasNavigator(CreateManifest(behavior, "1", "2")).LayoutMode.Should().Be(expected);
    }

    [Theory]
    [InlineData("1 2 3 4 5", "1 2+3 4+5")]
    [InlineData("1 2 3 4", "1 2+3 4")]
    [InlineData("1 2 3:non-paged 4 5", "1 2+4 3 5")]
    [InlineData("1:non-paged 2 3 4", "1 2 3+4")]
    [InlineData("1 2 3 4:facing-pages 5 6", "1 2+3 4 5+6")]
    [InlineData("1 2 3:facing-pages 4 5", "1 2 3 4+5")]
    [InlineData("1:facing-pages 2 3", "1 2+3")]
    [InlineData("1:non-paged 2:non-paged", "1 2")]
    public void Views_Should_PairFacingPages(string canvases, string expected)
    {
        Describe(new CanvasNavigator(CreateManifest("paged", canvases.Split(' ')))).Should().Equal(expected.Split(' '));
    }

    [Fact]
    public void Paging_Should_MoveByViewAndStopAtTheEnds()
    {
        var navigator = new CanvasNavigator(CreateManifest("paged", "1", "2", "3", "4"));
        var changes = 0;
        navigator.CurrentChanged += (_, _) => changes++;

        navigator.CanGoToPrevious.Should().BeFalse();
        navigator.GoToPrevious().Should().BeFalse();
        navigator.GoToNext().Should().BeTrue();
        Describe(navigator.CurrentView!.Canvases).Should().Be("2+3");

        navigator.GoTo(2); // the right page of the same spread
        navigator.CurrentIndex.Should().Be(2);
        navigator.GoToNext().Should().BeTrue();
        navigator.CurrentIndex.Should().Be(3);
        navigator.CanGoToNext.Should().BeFalse();
        navigator.GoToNext().Should().BeFalse();
        navigator.GoToPrevious().Should().BeTrue();
        navigator.CurrentIndex.Should().Be(1);
        changes.Should().Be(4);
    }

    [Fact]
    public void Paging_Should_SkipNonPagedCanvases_WhichCanStillBeOpened()
    {
        var navigator = new CanvasNavigator(CreateManifest("paged", "1:non-paged", "2", "3:non-paged", "4", "5"));
        navigator.CurrentIndex.Should().Be(1);

        navigator.GoToNext();
        navigator.CurrentIndex.Should().Be(3);

        navigator.GoTo(Id("3")).Should().BeTrue();
        navigator.CurrentView!.IsInPageOrder.Should().BeFalse();
        navigator.GoToPrevious().Should().BeTrue();
        navigator.CurrentIndex.Should().Be(1);
    }

    [Fact]
    public void NonPaged_Should_BeIgnored_WhenTheManifestIsNotPaged()
    {
        new CanvasNavigator(CreateManifest(null, "1", "2:non-paged")).Views.Should().OnlyContain(x => x.IsInPageOrder);
    }

    [Theory]
    [InlineData("left-to-right", 0, 0, 100, 0)]
    [InlineData("right-to-left", 100, 0, 0, 0)]
    [InlineData("top-to-bottom", 0, 0, 0, 200)]
    [InlineData("bottom-to-top", 0, 200, 0, 0)]
    public void Placements_Should_FollowTheViewingDirection(string direction, double x1, double y1, double x2, double y2)
    {
        var manifest = CreateManifest("continuous", "1", "2").SetViewingDirection(new ViewingDirection(direction));

        var view = new CanvasNavigator(manifest).Views.Should().ContainSingle().Which;

        view.Canvases.Select(x => x.Bounds).Should().Equal(new ContentRegion(x1, y1, 100, 200), new ContentRegion(x2, y2, 100, 200));
        view.Width.Should().Be(Math.Max(x1, x2) + 100);
        view.Height.Should().Be(Math.Max(y1, y2) + 200);
    }

    [Fact]
    public void Placements_Should_ScaleCanvasesOfASpreadToTheSameHeight()
    {
        var manifest = CreateManifest("paged", "1").AddItem(CreateCanvas("2", 100, 200)).AddItem(CreateCanvas("3", 300, 400));

        var view = new CanvasNavigator(manifest).Views[1];

        view.Canvases.Select(x => x.Bounds).Should().Equal(new ContentRegion(0, 0, 200, 400), new ContentRegion(200, 0, 300, 400));
        view.Canvases[0].ToContent(new ContentRegion(10, 20, 30, 40)).Should().Be(new ContentRegion(20, 40, 60, 80));
    }

    [Fact]
    public void ContinuousLayout_Should_MoveByCanvasWithinOneView()
    {
        var navigator = new CanvasNavigator(CreateManifest("continuous", "1", "2", "3"));

        navigator.GoToNext().Should().BeTrue();

        navigator.CurrentCanvas!.Bounds.Should().Be(new ContentRegion(100, 0, 100, 200));
        navigator.CurrentView.Should().BeSameAs(navigator.Views.Single());
        Describe(navigator.GetAdjacentCanvases()).Should().Be("3+1");
        Describe(navigator.CurrentView!.FindCanvases(new ContentRegion(150, 0, 100, 50))).Should().Be("2+3");
    }

    [Fact]
    public void GetAdjacentCanvases_Should_ReturnTheNeighboringViews()
    {
        var navigator = new CanvasNavigator(CreateManifest("paged", "1", "2", "3", "4", "5", "6"));
        navigator.GoTo(1);

        Describe(navigator.GetAdjacentCanvases()).Should().Be("4+5+1");
        Describe(navigator.GetAdjacentCanvases(2)).Should().Be("4+5+6+1");
        navigator.GetAdjacentCanvases(0).Should().BeEmpty();
    }

    [Fact]
    public void CurrentIndex_Should_BeginAtTheStartCanvas()
    {
        var manifest = CreateManifest("paged", "1", "2", "3").SetStart(Id("3") + "#t=1");

        new CanvasNavigator(manifest).CurrentIndex.Should().Be(2);
    }

    [Fact]
    public void GoTo_Should_IgnoreFragmentsAndRejectUnknownCanvases()
    {
        var navigator = new CanvasNavigator(CreateManifest(null, "1", "2"));

        navigator.GoTo(Id("2") + "#xywh=0,0,10,10").Should().BeTrue();
        navigator.CurrentIndex.Should().Be(1);
        navigator.GoTo(Id("9")).Should().BeFalse();
        navigator.CurrentIndex.Should().Be(1);
        navigator.Invoking(x => x.GoTo(2)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SequenceRange_Should_DefineTheDefaultOrder()
    {
        var manifest = CreateManifest(null, "1", "2", "3").AddStructure(new Structure("https://example.org/range/order")
            .AddBehavior(Behavior.Sequence)
            .AddCanvasReference(Id("3"))
            .AddItem(new Structure("https://example.org/range/nested").AddCanvasReference(Id("1") + "#xywh=0,0,1,1")));

        Describe(new CanvasNavigator(manifest)).Should().Equal("3", "1");
    }

    [Fact]
    public void SequenceRange_Should_BeIgnored_WhenItIsOnlyAReference()
    {
        var manifest = CreateManifest(null, "1", "2").AddStructure(new Structure("https://example.org/range/external").AddBehavior(Behavior.Sequence));

        Describe(new CanvasNavigator(manifest)).Should().Equal("1", "2");
    }

    [Fact]
    public void Range_Should_OverrideTheManifestWhereItSaysSo()
    {
        var range = new Structure("https://example.org/range/scroll", new Label("Scroll"))
            .AddBehavior(Behavior.Continuous)
            .SetViewingDirection(ViewingDirection.Ttb)
            .SetStartCanvas(Id("3"))
            .AddCanvasReference(Id("2"))
            .AddCanvasReference(Id("3"));

        var navigator = new CanvasNavigator(CreateManifest("paged", "1", "2", "3").AddStructure(range), range);

        navigator.LayoutMode.Should().Be(CanvasLayoutMode.Continuous);
        navigator.CurrentCanvas!.Bounds.Should().Be(new ContentRegion(0, 200, 100, 200));
        navigator.Canvases.Should().HaveCount(2);
    }

    [Fact]
    public void LayoutModeArgument_Should_OverrideTheManifest()
    {
        Describe(new CanvasNavigator(CreateManifest("paged", "1", "2", "3"), layoutMode: CanvasLayoutMode.Individuals)).Should().Equal("1", "2", "3");
    }

    [Theory]
    [InlineData(CanvasLayoutMode.Individuals)]
    [InlineData(CanvasLayoutMode.Paged)]
    [InlineData(CanvasLayoutMode.Continuous)]
    public void ManifestWithoutCanvases_Should_HaveNothingCurrent(CanvasLayoutMode layoutMode)
    {
        var navigator = new CanvasNavigator(CreateManifest(null), layoutMode: layoutMode);

        navigator.CurrentIndex.Should().Be(-1);
        navigator.CurrentView.Should().BeNull();
        navigator.CurrentCanvas.Should().BeNull();
        navigator.GoToNext().Should().BeFalse();
        navigator.GetAdjacentCanvases().Should().BeEmpty();
    }

    [Fact]
    public void Version2Sequence_Should_SupplyLayoutDirectionAndStart()
    {
        var manifest = IiifSerializer.DeserializeManifest("""
            {
              "@context": "http://iiif.io/api/presentation/2/context.json", "@id": "https://example.org/manifest", "@type": "sc:Manifest", "label": "m",
              "sequences": [{
                "@type": "sc:Sequence", "viewingHint": "paged", "viewingDirection": "right-to-left", "startCanvas": "https://example.org/canvas/2",
                "canvases": [
                  { "@id": "https://example.org/canvas/1", "@type": "sc:Canvas", "label": "1", "height": 200, "width": 100, "images": [] },
                  { "@id": "https://example.org/canvas/2", "@type": "sc:Canvas", "label": "2", "height": 200, "width": 100, "images": [] },
                  { "@id": "https://example.org/canvas/3", "@type": "sc:Canvas", "label": "3", "height": 200, "width": 100, "images": [] }
                ]
              }]
            }
            """);

        var navigator = new CanvasNavigator(manifest);

        Describe(navigator).Should().Equal("1", "2+3");
        navigator.CurrentCanvas!.Bounds.X.Should().Be(100, "the first page of a right-to-left spread is on the right");
    }
}
