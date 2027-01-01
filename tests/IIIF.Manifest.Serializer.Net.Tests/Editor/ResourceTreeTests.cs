using System;
using System.Collections.Generic;
using System.Linq;
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Tests.Editor;

public class ResourceTreeTests
{
    private static Structure Range(string id)
    {
        return new Structure(id, new Label(id));
    }

    private static Canvas CreateCanvas(string id)
    {
        return new Canvas(id, new Label("Page " + id), 200, 100);
    }

    private static Manifest CreateManifest(params Structure[] ranges)
    {
        var manifest = new Manifest("m", new Label("m")).AddItem(CreateCanvas("c1")).AddItem(CreateCanvas("c2"));
        foreach (var range in ranges) manifest.AddStructure(range);
        manifest.ClearChanges();
        return manifest;
    }

    // a(b(c1) c2), d, either nested or as the flat list of 2.x
    private static Manifest CreateBook(bool linked)
    {
        var b = Range("b").AddCanvasReference("c1");
        return linked
            ? CreateManifest(Range("a").AddRangeReference("b").AddCanvasReference("c2"), b, Range("d"))
            : CreateManifest(Range("a").AddItem(b).AddCanvasReference("c2"), Range("d"));
    }

    // "a(b c)" is a node a with the children b and c. References that stand for themselves have a star.
    private static string Describe(IEnumerable<ResourceNode> nodes)
    {
        return string.Join(" ", nodes.Select(x => x.Item.Id + (x.Item is RangeReference ? "*" : "") + (x.Children.Count > 0 ? $"({Describe(x.Children)})" : "")));
    }

    private static ResourceNode Node(ResourceTree tree, string id)
    {
        return Flatten(tree.Nodes).First(x => x.Item.Id == id && x.Item is not RangeReference);
    }

    private static IEnumerable<ResourceNode> Flatten(IEnumerable<ResourceNode> nodes)
    {
        return nodes.SelectMany(x => Flatten(x.Children).Prepend(x));
    }

    // What is on screen always has to be what a new tree would show.
    private static void AssertInSync(ResourceTree tree, Manifest manifest)
    {
        Describe(tree.Nodes).Should().Be(Describe((tree is RangeTree ? (ResourceTree)new RangeTree(manifest) : new StructureTree(manifest)).Nodes));
        foreach (var node in Flatten(tree.Nodes)) node.Children.Should().OnlyContain(x => x.Parent == node);
    }

    [Fact]
    public void StructureTree_Should_ShowTheWholeDocument()
    {
        var manifest = CreateBook(false);
        var canvas = (Canvas)manifest.Items.First();
        canvas.AddAnnotation(new Annotation("image", new ImageResource("i.jpg", "image/jpeg"), "c1#xywh=1,2,3,4"));
        canvas.AddAnnotationPageReference(new AnnotationPage("comments"));

        var tree = new StructureTree(new Collection("top", new Label("top")).AddItem(new Collection("empty", new Label("empty"))).AddItem(manifest));

        Describe(tree.Nodes).Should().Be("top(empty m(c1(c1/page(image) comments) c2 a(b(c1) c2) d))");
        tree.Root.IsExpanded.Should().BeTrue();
        tree.Find(canvas)!.Target.Should().Be(new CanvasTarget("c1", null));
        Node(tree, "image").Target.Should().Be(new CanvasTarget("c1", new ContentRegion(1, 2, 3, 4)));
        Node(tree, "a").Target.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RangeTree_Should_LookTheSame_ForNestedAndLinkedRanges(bool linked)
    {
        var tree = new RangeTree(CreateBook(linked));

        Describe(tree.Nodes).Should().Be("a(b(c1) c2) d");
        Node(tree, "b").Item.Should().BeOfType<Structure>();
        Node(tree, "c1").Label.Single().Value.Should().Be("Page c1");
    }

    [Fact]
    public void RangeTree_Should_ReadVersion2Documents()
    {
        var manifest = IiifSerializer.DeserializeManifest("""
            { "@context": "http://iiif.io/api/presentation/2/context.json", "@id": "m", "@type": "sc:Manifest", "label": "m",
              "structures": [
                { "@id": "top", "@type": "sc:Range", "label": "Contents", "viewingHint": "top", "ranges": ["one", "two"] },
                { "@id": "one", "@type": "sc:Range", "label": "One", "canvases": ["c1", "c2#xywh=1,2,3,4"] },
                { "@id": "two", "@type": "sc:Range", "label": "Two", "ranges": ["one"] }] }
            """);

        Describe(new RangeTree(manifest).Nodes).Should().Be("top(one(c1 c2#xywh=1,2,3,4) two(one*))");
    }

    [Fact]
    public void RangeTree_Should_ShowRangesThatOnlyReferToEachOther()
    {
        var tree = new RangeTree(CreateManifest(Range("a").AddRangeReference("b"), Range("b").AddRangeReference("a"), Range("c")));

        Describe(tree.Nodes).Should().Be("c a(b(a*))");
    }

    [Fact]
    public void Tree_Should_FollowChangesMadeElsewhere_AndKeepItsNodes()
    {
        var manifest = CreateBook(false);
        using var tree = new StructureTree(manifest);
        var a = Node(tree, "a");
        var notified = new List<string?>();
        a.PropertyChanged += (_, e) => notified.Add(e.PropertyName);

        manifest.MoveItem(1, 0).InsertItem(1, CreateCanvas("c3"));
        ((Structure)a.Item).SetLabel([new Label("new", "en")]);

        Describe(tree.Nodes).Should().Be("m(c2 c3 c1 a(b(c1) c2) d)");
        Node(tree, "a").Should().BeSameAs(a);
        a.Label.Single().Value.Should().Be("new");
        notified.Should().Equal(nameof(ResourceNode.Label));

        // Something that was added later is followed as well.
        ((Canvas)Node(tree, "c3").Item).AddAnnotationPageReference(new AnnotationPage("comments"));
        Describe(tree.Nodes).Should().Contain("c3(comments)");

        tree.Dispose();
        manifest.RemoveItem(manifest.Items.First());
        Describe(tree.Nodes).Should().StartWith("m(c2");
    }

    [Fact]
    public void Trees_Should_ShareTheSelection()
    {
        var manifest = CreateBook(true);
        var selection = new SelectionModel();
        var structure = new StructureTree(manifest, selection);
        var ranges = new RangeTree(manifest, selection);
        var notified = new List<string>();
        foreach (var node in Flatten(structure.Nodes)) node.PropertyChanged += (_, e) => notified.Add($"{node.Item.Id}.{e.PropertyName}");

        Node(ranges, "b").IsSelected = true;

        Node(structure, "b").IsSelected.Should().BeTrue();
        selection.Current.Should().BeSameAs(Node(ranges, "b").Item);

        selection.Select(Node(structure, "d").Item);
        Node(ranges, "b").IsSelected.Should().BeFalse();
        notified.Should().Equal("b.IsSelected", "b.IsSelected", "d.IsSelected");

        ranges.Remove(Node(ranges, "d"));
        selection.Items.Should().BeEmpty();
    }

    [Fact]
    public void Reveal_Should_ExpandTheNodesAbove()
    {
        var tree = new RangeTree(CreateBook(false));

        tree.Reveal(Node(tree, "c1").Item).Should().BeSameAs(Node(tree, "c1"));

        Flatten(tree.Nodes).Where(x => x.IsExpanded).Select(x => x.Item.Id).Should().Equal("a", "b");
        tree.Reveal(new CanvasReference("c1")).Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Insert_Should_KeepToTheStyleOfTheManifest(bool linked)
    {
        var manifest = CreateBook(linked);
        var tree = new RangeTree(manifest);

        tree.Insert(Range("first"), null, 0);
        tree.Insert(Range("x"), Node(tree, "a"), 1).Parent.Should().BeSameAs(Node(tree, "a"));
        tree.Insert(new CanvasReference("c2#xywh=0,0,5,5"), Node(tree, "x"));
        tree.Insert(Range("last"));

        Describe(tree.Nodes).Should().Be("first a(b(c1) x(c2#xywh=0,0,5,5) c2) d last");
        Node(tree, "x").Entry.Should().BeOfType(linked ? typeof(RangeReference) : typeof(Structure));
        AssertInSync(tree, manifest);
        tree.Invoking(x => x.Insert(Range("b"))).Should().Throw<ArgumentException>();
        tree.Invoking(x => x.Insert(Range("y"), null, 5)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Remove_Should_RemoveEverythingBelow(bool linked)
    {
        var manifest = CreateBook(linked);
        var tree = new RangeTree(manifest);

        tree.Remove(Node(tree, "c2"));
        Describe(tree.Nodes).Should().Be("a(b(c1)) d");

        tree.Remove(Node(tree, "a"));
        Describe(tree.Nodes).Should().Be("d");
        manifest.Structures.Select(x => x.Id).Should().Equal("d");
        manifest.Items.Should().HaveCount(2);
    }

    [Fact]
    public void Remove_Should_KeepRangesThatAreUsedElsewhere_AndLeaveNoDeadReferences()
    {
        var manifest = CreateManifest(
            Range("a").AddRangeReference("shared"), Range("shared").AddCanvasReference("c1"),
            Range("z").AddRangeReference("shared").AddRangeReference("gone"), Range("y").AddRangeReference("gone"), Range("gone"));
        var tree = new RangeTree(manifest);
        Describe(tree.Nodes).Should().Be("a(shared(c1)) z(shared* gone) y(gone*)");

        tree.Remove(Node(tree, "a"));
        Describe(tree.Nodes).Should().Be("z(shared(c1) gone) y(gone*)");

        tree.Remove(Node(tree, "gone"));
        Describe(tree.Nodes).Should().Be("z(shared(c1)) y");
        manifest.Structures.Select(x => x.Id).Should().Equal("shared", "z", "y");
    }

    [Theory]
    [InlineData(false, "b", null, 0, "b(c1) a(c2) d")]
    [InlineData(true, "b", null, 0, "b(c1) a(c2) d")]
    [InlineData(false, "b", null, null, "a(c2) d b(c1)")]
    [InlineData(true, "b", null, null, "a(c2) d b(c1)")]
    [InlineData(false, "b", "d", null, "a(c2) d(b(c1))")]
    [InlineData(true, "b", "d", null, "a(c2) d(b(c1))")]
    [InlineData(false, "d", "a", 1, "a(b(c1) d c2)")]
    [InlineData(true, "d", "a", 1, "a(b(c1) d c2)")]
    [InlineData(false, "b", "a", 1, "a(c2 b(c1)) d")]
    [InlineData(true, "b", "a", 1, "a(c2 b(c1)) d")]
    [InlineData(false, "c2", "a", 0, "a(c2 b(c1)) d")]
    [InlineData(false, "c2", "b", 0, "a(b(c2 c1)) d")]
    [InlineData(false, "a", null, 1, "d a(b(c1) c2)")]
    [InlineData(true, "a", null, 1, "d a(b(c1) c2)")]
    [InlineData(true, "d", null, 0, "d a(b(c1) c2)")]
    [InlineData(true, "d", null, 1, "a(b(c1) c2) d")]
    public void Move_Should_KeepNodesAndSelection(bool linked, string id, string? parentId, int? index, string expected)
    {
        var manifest = CreateBook(linked);
        var selection = new SelectionModel();
        var tree = new RangeTree(manifest, selection);
        var structure = new StructureTree(manifest, selection);
        var node = Node(tree, id);
        node.IsSelected = true;
        node.IsExpanded = true;

        tree.Move(node, parentId is null ? null : Node(tree, parentId), index);

        Describe(tree.Nodes).Should().Be(expected);
        Node(tree, id).Should().BeSameAs(node);
        node.IsSelected.Should().BeTrue();
        node.IsExpanded.Should().BeTrue();
        AssertInSync(tree, manifest);
        AssertInSync(structure, manifest);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Move_Should_LeaveNoChange_WhenItIsUndone(bool linked)
    {
        var manifest = CreateBook(linked);
        var tree = new RangeTree(manifest);

        tree.Move(Node(tree, "b"), Node(tree, "a"), 1);
        manifest.HasChanges.Should().BeTrue();

        tree.Move(Node(tree, "b"), Node(tree, "a"), 0);
        manifest.HasChanges.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Move_Should_RejectImpossibleTargets(bool linked)
    {
        var tree = new RangeTree(CreateBook(linked));

        tree.CanMove(Node(tree, "a"), Node(tree, "a")).Should().BeFalse();
        tree.CanMove(Node(tree, "a"), Node(tree, "b")).Should().BeFalse();
        tree.CanMove(Node(tree, "c1"), null).Should().BeFalse();
        tree.CanMove(Node(tree, "d"), Node(tree, "c1")).Should().BeFalse();
        tree.CanMove(Node(tree, "a"), Node(tree, "d")).Should().BeTrue();
        tree.Invoking(x => x.Move(Node(x, "a"), Node(x, "b"))).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Edits_Should_KeepUsingReferences_AfterTheLastOneIsGone()
    {
        var manifest = CreateBook(true);
        var tree = new RangeTree(manifest);

        tree.Move(Node(tree, "b"), null);
        tree.Move(Node(tree, "b"), Node(tree, "a"), 0);

        Describe(tree.Nodes).Should().Be("a(b(c1) c2) d");
        Node(tree, "b").Entry.Should().BeOfType<RangeReference>();
        manifest.Structures.Select(x => x.Id).Should().BeEquivalentTo("a", "b", "d");

        tree.Remove(Node(tree, "b"));
        tree.Insert(Range("x"), Node(tree, "a")).Entry.Should().BeOfType<RangeReference>();
        manifest.Structures.Select(x => x.Id).Should().Contain("x");
    }

    [Fact]
    public void Move_Should_HandleSharedRanges()
    {
        var tree = new RangeTree(CreateManifest(
            Range("a").AddRangeReference("shared"), Range("z").AddRangeReference("shared"), Range("y"), Range("shared").AddCanvasReference("c1")));

        tree.CanMove(Node(tree, "shared"), null).Should().BeFalse();
        tree.Move(Node(tree, "shared"), Node(tree, "y"));
        Describe(tree.Nodes).Should().Be("a z(shared(c1)) y(shared*)");

        tree.Remove(Node(tree, "y"));
        tree.CanMove(Node(tree, "shared"), null).Should().BeTrue();
        tree.Move(Node(tree, "shared"), null, 0);
        Describe(tree.Nodes).Should().Be("shared(c1) a z");
    }

    [Fact]
    public void Edits_Should_Survive_SurviveSerialization()
    {
        foreach (var linked in new[] { false, true })
            foreach (var version in new[] { IiifPresentationVersion.V2_1, IiifPresentationVersion.V3_0 })
            {
                var manifest = CreateBook(linked);
                var tree = new RangeTree(manifest);
                tree.Insert(Range("x"), Node(tree, "a"), 0);
                tree.Insert(new CanvasReference("c1"), Node(tree, "d"));
                tree.Move(Node(tree, "d"), Node(tree, "x"));
                tree.Move(Node(tree, "b"), null, 0);

                var copy = IiifSerializer.DeserializeManifest(IiifSerializer.Serialize(manifest, new IiifSerializerOptions(version)));

                Describe(new RangeTree(copy).Nodes).Should().Be("b(c1) a(x(d(c1)) c2)", $"linked: {linked}, {version}");
            }
    }
}
