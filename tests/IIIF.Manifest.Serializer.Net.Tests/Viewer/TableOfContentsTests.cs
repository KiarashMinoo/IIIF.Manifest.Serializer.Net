using System.Collections.Generic;
using System.Linq;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Tests.Viewer;

public class TableOfContentsTests
{
    private static Manifest CreateManifest(params Structure[] ranges)
    {
        var manifest = new Manifest("m", new Label("m"))
            .AddItem(new Canvas("c1", new Label("1"), 200, 100))
            .AddItem(new Canvas("c2", new Label("2"), 200, 100));
        foreach (var range in ranges) manifest.AddStructure(range);
        return manifest;
    }

    private static Structure Range(string name)
    {
        return new Structure(name, new Label(name));
    }

    // "a(b c)" is an entry a with the children b and c.
    private static string Describe(IEnumerable<TableOfContentsEntry> entries)
    {
        return string.Join(" ", entries.Select(x => x.Range.Id + (x.Children.Count > 0 ? $"({Describe(x.Children)})" : "")));
    }

    [Fact]
    public void Entries_Should_FollowNestedRanges()
    {
        var manifest = CreateManifest(Range("a")
            .AddItem(Range("b").AddCanvasReference("c1"))
            .AddItem(Range("c").AddCanvasReference("c2#xywh=10,20,30,40")));

        var toc = manifest.GetTableOfContents();

        Describe(toc).Should().Be("a(b c)");
        toc[0].Target.Should().Be(new CanvasTarget("c1", null));
        toc[0].Canvases.Select(x => x.CanvasId).Should().Equal("c1", "c2");
        toc[0].Children[1].Target.Should().Be(new CanvasTarget("c2", new ContentRegion(10, 20, 30, 40)));
    }

    [Fact]
    public void Entries_Should_LeaveOutRangesThatAreNotForNavigation()
    {
        var manifest = CreateManifest(
            Range("order").AddBehavior(Behavior.Sequence),
            Range("thumbnails").AddBehavior(Behavior.ThumbnailNav).AddItem(Range("scene")),
            Range("a").AddItem(Range("blank").AddBehavior(Behavior.NoNav).AddItem(Range("hidden"))).AddItem(new Structure("unlabeled").AddItem(Range("b"))));

        Describe(manifest.GetTableOfContents()).Should().Be("a(b)");
    }

    [Fact]
    public void Entries_Should_ResolveVersion2References()
    {
        var manifest = CreateManifest(
            Range("b").AddCanvasReference("c1"),
            Range("a").AddRangeReference("b").AddRangeReference("missing"),
            Range("c").SetStartCanvas("c2").AddCanvasReference("c1").AddCanvasReference("c2"));

        var toc = manifest.GetTableOfContents();

        Describe(toc).Should().Be("a(b) c");
        toc[1].Target!.CanvasId.Should().Be("c2");
    }

#pragma warning disable CS0618 // 2.x input
    [Fact]
    public void SingleTopRange_Should_BeReplacedByItsChildren()
    {
        var manifest = CreateManifest(
            Range("top").SetViewingHint(ViewingHint.Top).AddRangeReference("a").AddRangeReference("b"),
            Range("a"), Range("b"), Range("unrelated"));

        Describe(manifest.GetTableOfContents()).Should().Be("a b");
    }

    [Fact]
    public void SeveralTopRanges_Should_BeKeptAsAlternatives()
    {
        var manifest = CreateManifest(
            Range("physical").SetViewingHint(ViewingHint.Top).AddRangeReference("a"),
            Range("logical").SetViewingHint(ViewingHint.Top).AddRangeReference("a"),
            Range("a"));

        Describe(manifest.GetTableOfContents()).Should().Be("physical(a) logical(a)");
    }
#pragma warning restore CS0618

    [Fact]
    public void CircularReferences_Should_EndTheTree()
    {
        var manifest = CreateManifest(
            Range("a").AddRangeReference("b"),
            Range("b").AddCanvasReference("c1").AddRangeReference("c"),
            Range("c").AddRangeReference("b"));

        var toc = manifest.GetTableOfContents();

        Describe(toc).Should().Be("a(b(c))");
        toc[0].Canvases.Should().ContainSingle();
    }

    [Fact]
    public void ManifestWithoutRanges_Should_HaveNoEntries()
    {
        CreateManifest().GetTableOfContents().Should().BeEmpty();
    }

    [Theory]
    [InlineData("xywh=pixel:1,2,3,4", 1, 2, 3, 4)]
    [InlineData("t=5&xywh=1.5,2,3,4", 1.5, 2, 3, 4)]
    [InlineData("xywh=percent:50,25,50,75", 50, 50, 50, 150)]
    public void TargetRegion_Should_BeInCanvasCoordinates(string fragment, double x, double y, double width, double height)
    {
        var manifest = CreateManifest(Range("a").AddCanvasReference("c1#" + fragment));

        manifest.GetTableOfContents()[0].Target!.Region.Should().Be(new ContentRegion(x, y, width, height));
    }

    [Theory]
    [InlineData("t=5")]
    [InlineData("xywh=1,2,3")]
    [InlineData("xywh=1,2,0,4")]
    [InlineData("xywh=a,b,c,d")]
    public void TargetRegion_Should_BeNull_WhenTheFragmentSelectsNoArea(string fragment)
    {
        CreateManifest(Range("a").AddCanvasReference("c1#" + fragment)).GetTableOfContents()[0].Target.Should().Be(new CanvasTarget("c1", null));
    }
}
