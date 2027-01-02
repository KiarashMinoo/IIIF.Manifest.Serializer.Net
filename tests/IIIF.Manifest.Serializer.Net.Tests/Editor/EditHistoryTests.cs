using System;
using System.Collections.Generic;
using System.Linq;
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties.MetadataProperty;

namespace IIIF.Manifests.Serializer.Tests.Editor;

public class EditHistoryTests
{
    private static Canvas CreateCanvas(string id)
    {
        return new Canvas(id, new Label(id), 200, 100);
    }

    private static Annotation CreateImage(string id, string canvasId)
    {
        return new Annotation(id, new ImageResource(id + ".jpg", "image/jpeg"), canvasId);
    }

    private static Structure Range(string id)
    {
        return new Structure(id, new Label(id));
    }

    // a(b(c1) c2), d, either nested or as the flat list of 2.x
    private static Manifest CreateBook(bool linked = false)
    {
        var b = Range("b").AddCanvasReference("c1");
        var a = linked ? Range("a").AddRangeReference("b") : Range("a").AddItem(b);
        var manifest = new Manifest("m", new Label("m"))
            .AddItem(CreateCanvas("c1").AddAnnotation(CreateImage("i1", "c1")).AddAnnotation(CreateImage("i2", "c1")))
            .AddItem(CreateCanvas("c2"))
            .AddItem(CreateCanvas("c3"))
            .AddMetadata(new Metadata("Author", "A", "en").AddValue("B", "de"))
            .AddMetadata(new Metadata("Year", "1900"))
            .AddStructure(a.AddCanvasReference("c2"));
        if (linked) manifest.AddStructure(b);
        manifest.AddStructure(Range("d"));
        manifest.ClearChanges();
        return manifest;
    }

    private static Canvas FindCanvas(Manifest manifest, string id)
    {
        return manifest.Items.OfType<Canvas>().First(x => x.Id == id);
    }

    private static ResourceNode Node(ResourceTree tree, string id)
    {
        return Flatten(tree.Nodes).First(x => x.Item.Id == id && x.Item is not RangeReference);

        static IEnumerable<ResourceNode> Flatten(IEnumerable<ResourceNode> nodes)
        {
            return nodes.SelectMany(x => Flatten(x.Children).Prepend(x));
        }
    }

    private static string Serialize(Manifest manifest)
    {
        return IiifSerializer.Serialize(manifest, new IiifSerializerOptions(IiifPresentationVersion.V3_0));
    }

    private static List<Action> CreateEdits(Manifest manifest, EditHistory history, RangeTree tree)
    {
        void Do(Func<IEditCommand> create) => history.Execute(create()).Should().BeTrue();
        AnnotationPage Page() => (AnnotationPage)FindCanvas(manifest, "c1").Items.First();

        return
        [
            () => Do(() => EditCommands.Insert(manifest, CreateCanvas("new"), 1)),
            () => Do(() => EditCommands.Move(manifest, FindCanvas(manifest, "c3"), 0)),
            () => Do(() => EditCommands.AddAnnotation(FindCanvas(manifest, "new"), CreateImage("i3", "new"))),
            () => Do(() => EditCommands.AddAnnotation(FindCanvas(manifest, "c1"), CreateImage("i1", "c1"))),
            () => Do(() => EditCommands.Move(Page(), Page().Items.Last(), 0)),
            () => Do(() => EditCommands.Remove(Page(), Page().Items.Last())),
            () => Do(() => EditCommands.SetLabel(manifest, [new Label("m", "en"), new Label("m", "de")])),
            () => Do(() => EditCommands.SetSummary(manifest, [new Description("s")])),
            () => Do(() => EditCommands.SetRights(manifest, new Rights("https://example.org/1"))),
            () => Do(() => EditCommands.SetRights(manifest, null)),
            () => Do(() => EditCommands.SetRequiredStatement(manifest, new RequiredStatement(new Label("l"), new Description("v")))),
            () => Do(() => EditCommands.InsertMetadata(manifest, new Metadata("Place", "P"), 1)),
            () => Do(() => EditCommands.MoveMetadata(manifest, manifest.Metadata.Last(), 0)),
            () => Do(() => EditCommands.ReplaceMetadata(manifest, manifest.Metadata.ElementAt(1), new Metadata("Writer", "W"))),
            () => Do(() => EditCommands.RemoveMetadata(manifest, manifest.Metadata.First())),
            () => tree.Insert(Range("x"), Node(tree, "a"), 1),
            () => tree.Insert(new CanvasReference("c3"), Node(tree, "x")),
            () => tree.Move(Node(tree, "b"), null, 0),
            () => tree.Move(Node(tree, "d"), Node(tree, "x"), 0),
            () => tree.Move(Node(tree, "c3"), Node(tree, "x"), 0),
            () => tree.Remove(Node(tree, "x")),
            () => Do(() => EditCommands.Remove(manifest, FindCanvas(manifest, "c1"))),
            () => tree.Remove(Node(tree, "a")),
            () => Do(() => EditCommands.Remove(manifest, FindCanvas(manifest, "c2")))
        ];
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 12)]
    [InlineData(true, 12)]
    [InlineData(false, 19)]
    [InlineData(true, 19)]
    [InlineData(false, 24)]
    [InlineData(true, 24)]
    [InlineData(false, 0, IiifPresentationVersion.V2_1)]
    [InlineData(true, 0, IiifPresentationVersion.V2_1)]
    [InlineData(false, 12, IiifPresentationVersion.V2_1)]
    [InlineData(true, 12, IiifPresentationVersion.V2_1)]
    [InlineData(false, 0, IiifPresentationVersion.V3_0)]
    [InlineData(true, 0, IiifPresentationVersion.V3_0)]
    [InlineData(false, 12, IiifPresentationVersion.V3_0)]
    [InlineData(true, 12, IiifPresentationVersion.V3_0)]
    public void UndoAndRedo_Should_RestoreEveryState_AndOnlyBeCleanWhereItWasSaved(bool linked, int savedAt, IiifPresentationVersion? openedFrom = null)
    {
        var manifest = CreateBook(linked);
        if (openedFrom is { } version) manifest = IiifSerializer.DeserializeManifest(IiifSerializer.Serialize(manifest, new IiifSerializerOptions(version)));
        manifest.HasChanges.Should().BeFalse();
        var history = new EditHistory();
        using var tree = new RangeTree(manifest, null, history);
        var states = new List<string> { Serialize(manifest) };
        foreach (var edit in CreateEdits(manifest, history, tree))
        {
            edit();
            states.Add(Serialize(manifest));
            if (states.Count - 1 == savedAt) manifest.ClearChanges();
        }

        states.Should().HaveCount(25);
        for (var i = states.Count - 1; i > 0; i--)
        {
            Check(i);
            history.Undo().Should().BeTrue();
        }

        history.Undo().Should().BeFalse();
        for (var i = 0; i < states.Count - 1; i++)
        {
            Check(i);
            history.Redo().Should().BeTrue();
        }

        Check(states.Count - 1);
        history.Redo().Should().BeFalse();

        void Check(int step)
        {
            Serialize(manifest).Should().Be(states[step], $"of step {step}");
            // Without the rights that step 9 adds, step 10 is the same as step 8.
            manifest.HasChanges.Should().Be(states[step] != states[savedAt], $"of step {step}");
            manifest.GetChanges().Any().Should().Be(manifest.HasChanges);
            Describe(tree).Should().Be(Describe(new RangeTree(manifest)));
        }

        static string Describe(RangeTree tree) => string.Join(" ", tree.Nodes.Select(DescribeNode));
        static string DescribeNode(ResourceNode node) => $"{node.Item.Id}({string.Join(" ", node.Children.Select(DescribeNode))})";
    }

    [Fact]
    public void RemovingACanvas_Should_RemoveItsReferences_UnlessAnotherOneHasTheSameId()
    {
        var manifest = CreateBook();
        var history = new EditHistory();
        var a = manifest.Structures.First();
        a.AddCanvasReference("c2#xywh=0,0,5,5");

        history.Execute(EditCommands.Remove(manifest, FindCanvas(manifest, "c2")));
        a.Items.Select(x => x.Id).Should().Equal("b");
        history.Undo();
        a.Items.Select(x => x.Id).Should().Equal("b", "c2", "c2#xywh=0,0,5,5");

        manifest.AddItem(CreateCanvas("c2"));
        history.Execute(EditCommands.Remove(manifest, FindCanvas(manifest, "c2")));
        a.Items.Should().HaveCount(3);
    }

    [Fact]
    public void AnnotationPagesBesideTheItems_Should_BeMovableAndRemovable()
    {
        var canvas = CreateCanvas("c");
        var pages = new[] { new AnnotationPage("p1"), new AnnotationPage("p2") };
        foreach (var page in pages) canvas.AddAnnotationPageReference(page);
        var history = new EditHistory();

        history.Execute(EditCommands.Move(canvas, pages[1], 0));
        history.Execute(EditCommands.Remove(canvas, pages[0]));
        canvas.Annotations.Should().Equal(pages[1]);

        history.Undo();
        history.Undo();
        canvas.Annotations.Should().Equal(pages);
    }

    [Fact]
    public void InsertAnnotationPage_Should_AddItBesideTheItems()
    {
        var canvas = CreateCanvas("c");
        var last = new AnnotationPage("last");
        canvas.AddAnnotationPageReference(last);
        canvas.AcceptChanges();
        var items = canvas.Items.ToList();
        var (first, end) = (new AnnotationPage("first"), new AnnotationPage("end"));
        var history = new EditHistory();

        history.Execute(EditCommands.InsertAnnotationPage(canvas, first, 0));
        history.Execute(EditCommands.InsertAnnotationPage(canvas, end));
        canvas.Annotations.Should().Equal(first, last, end);
        canvas.Items.Should().Equal(items);

        history.Undo();
        history.Undo();
        canvas.Annotations.Should().Equal(last);
        canvas.HasChanges.Should().BeFalse();
    }

    [Fact]
    public void Undo_Should_KeepFollowingAValueThatWasRemoved()
    {
        var statement = new RequiredStatement(new Label("l"), new Description("v"));
        var manifest = new Manifest("m", new Label("m")).SetRequiredStatement(statement);
        manifest.ClearChanges();
        var history = new EditHistory();
        history.Execute(EditCommands.SetRequiredStatement(manifest, null));
        history.Undo();
        manifest.HasChanges.Should().BeFalse();

        var notified = 0;
        manifest.PropertyChanged += (_, _) => notified++;
        statement.Label.First().SetLanguage("en");

        notified.Should().Be(1);
    }

    [Fact]
    public void Coalescing_Should_UndoContinuousChangesInOneStep()
    {
        var manifest = CreateBook();
        var canvas = FindCanvas(manifest, "c1");
        var history = new EditHistory();
        void Drag(int width) => history.Execute(EditCommands.Set(canvas, "Width", () => canvas.Width, x => canvas.SetWidth(x!.Value), width), true);

        Drag(101);
        Drag(102);
        Drag(103);
        history.EndCoalescing();
        Drag(104);
        Drag(105);

        history.Undo();
        canvas.Width.Should().Be(103);
        Drag(106); // a new step, even though it follows one that could be merged
        history.Undo();
        canvas.Width.Should().Be(103);
        history.Undo();
        canvas.Width.Should().Be(100);
        history.CanUndo.Should().BeFalse();
        manifest.HasChanges.Should().BeFalse();
        history.Redo();
        canvas.Width.Should().Be(103);
    }

    [Fact]
    public void Set_Should_PutBackThatThereWasNoValue()
    {
        var canvas = CreateCanvas("c");
        canvas.ClearChanges();
        var history = new EditHistory();
        var thumbnail = new Thumbnail("t.jpg");

        history.Execute(EditCommands.Set(canvas, "Thumbnail", () => canvas.Thumbnail, x => canvas.SetThumbnail(x!), thumbnail));
        canvas.Thumbnail.Should().BeSameAs(thumbnail);
        history.Undo();

        canvas.Thumbnail.Should().BeNull();
        canvas.HasChanges.Should().BeFalse();
    }

    [Fact]
    public void Coalescing_Should_KeepDifferentTargetsApart()
    {
        var manifest = CreateBook();
        var history = new EditHistory();

        history.Execute(EditCommands.SetLabel(FindCanvas(manifest, "c1"), [new Label("x")]), true);
        history.Execute(EditCommands.SetLabel(FindCanvas(manifest, "c2"), [new Label("x")]), true);
        history.Execute(EditCommands.SetLabel(FindCanvas(manifest, "c2"), [new Label("xy")]));
        history.Execute(EditCommands.SetLabel(FindCanvas(manifest, "c2"), [new Label("xyz")]), true);

        var steps = 0;
        while (history.Undo()) steps++;
        steps.Should().Be(4);
    }

    [Fact]
    public void Coalescing_Should_WorkWhileTypingInAMetadataEntry()
    {
        var manifest = CreateBook();
        var original = manifest.Metadata.ToArray();
        var history = new EditHistory();
        var entry = original[0];
        foreach (var text in new[] { "X", "XY", "XYZ" })
        {
            var next = new Metadata("Author", text);
            history.Execute(EditCommands.ReplaceMetadata(manifest, entry, next), true);
            entry = next;
        }

        manifest.Metadata.Should().Equal(entry, original[1]);
        history.Undo();
        manifest.Metadata.Should().Equal(original);
        manifest.HasChanges.Should().BeFalse();
        history.CanUndo.Should().BeFalse();
        history.Redo();
        manifest.Metadata.Should().Equal(entry, original[1]);
    }

    [Fact]
    public void MaxDepth_Should_ForgetTheOldestSteps()
    {
        var manifest = new Manifest("m", new Label("0"));
        var history = new EditHistory(2);
        foreach (var text in new[] { "1", "2", "3" }) history.Execute(EditCommands.SetLabel(manifest, [new Label(text)]));

        history.Undo().Should().BeTrue();
        history.Undo().Should().BeTrue();
        history.Undo().Should().BeFalse();
        manifest.Label.Single().Value.Should().Be("1");

        new EditHistory(0).Execute(EditCommands.SetLabel(manifest, [new Label("4")])).Should().BeTrue();
        manifest.Label.Single().Value.Should().Be("4");
        FluentActions.Invoking(() => new EditHistory(-1)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Execute_Should_IgnoreChangesWithoutEffect_AndDropWhatWasUndone()
    {
        var manifest = CreateBook();
        var history = new EditHistory();
        using var tree = new RangeTree(manifest, null, history);
        history.Execute(EditCommands.SetRights(manifest, new Rights("r")));
        history.Undo();

        history.Execute(EditCommands.SetRights(manifest, null)).Should().BeFalse();
        history.Execute(EditCommands.SetLabel(manifest, [new Label("m")])).Should().BeFalse();
        history.Execute(EditCommands.Move(manifest, manifest.Items.First(), 0)).Should().BeFalse();
        tree.Move(Node(tree, "d"), null);
        history.CanRedo.Should().BeTrue();
        history.CanUndo.Should().BeFalse();

        // Labels are equal without their languages, but this is a change.
        history.Execute(EditCommands.SetLabel(manifest, [new Label("m", "en")])).Should().BeTrue();
        history.CanRedo.Should().BeFalse();
    }

    [Fact]
    public void Commands_Should_TellButtonsWhetherTheyAreEnabled()
    {
        var manifest = CreateBook();
        var history = new EditHistory();
        var notified = new List<string?>();
        history.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        history.UndoCommand.CanExecuteChanged += (_, _) => notified.Add("Undo:" + history.UndoCommand.CanExecute(null));
        history.RedoCommand.CanExecuteChanged += (_, _) => notified.Add("Redo:" + history.RedoCommand.CanExecute(null));

        history.Execute(EditCommands.SetRights(manifest, new Rights("1")));
        history.Execute(EditCommands.SetRights(manifest, new Rights("2")));
        notified.Should().Equal("CanUndo", "Undo:True");

        notified.Clear();
        history.UndoCommand.Execute(null);
        manifest.Rights!.Value.Should().Be("1");
        history.RedoCommand.Execute(null);
        manifest.Rights!.Value.Should().Be("2");
        notified.Should().Equal("CanRedo", "Redo:True", "CanRedo", "Redo:False");

        notified.Clear();
        history.Clear();
        notified.Should().Equal("CanUndo", "Undo:False");
        manifest.Rights!.Value.Should().Be("2");
    }

    [Fact]
    public void Group_Should_BeOneStep_AndTakeEverythingBack_WhenItFails()
    {
        var manifest = CreateBook();
        var before = Serialize(manifest);
        var history = new EditHistory();
        var canvas = CreateCanvas("new");

        history.Execute(EditCommands.Group(EditCommands.Insert(manifest, canvas), EditCommands.AddAnnotation(canvas, CreateImage("i", "new"))));
        history.Undo();
        Serialize(manifest).Should().Be(before);
        history.CanUndo.Should().BeFalse();

        history.Invoking(x => x.Execute(EditCommands.Group(EditCommands.Insert(manifest, CreateCanvas("other")), EditCommands.Insert(manifest, CreateCanvas("last"), 99))))
            .Should().Throw<ArgumentOutOfRangeException>();
        Serialize(manifest).Should().Be(before);
        history.CanUndo.Should().BeFalse();
        history.CanRedo.Should().BeTrue();
    }

    [Fact]
    public void Undo_Should_KeepWhatWasChangedElsewhere()
    {
        var manifest = CreateBook();
        var history = new EditHistory();
        history.Execute(EditCommands.Insert(manifest, CreateCanvas("new"), 3));
        history.Execute(EditCommands.Remove(manifest, FindCanvas(manifest, "c3")));

        manifest.InsertItem(0, CreateCanvas("other")).RemoveItem(FindCanvas(manifest, "new"));

        history.Undo();
        history.Undo();
        manifest.Items.Select(x => x.Id).Should().BeEquivalentTo("other", "c1", "c2", "c3");
    }

    [Fact]
    public void ChangesInEventsOfAChange_Should_BeRejected()
    {
        var manifest = CreateBook();
        var history = new EditHistory();
        Exception? exception = null;
        manifest.PropertyChanged += (_, _) => exception = Record.Exception(() => history.Execute(EditCommands.SetSummary(manifest, [new Description("s")])));

        history.Execute(EditCommands.SetRights(manifest, new Rights("1"))).Should().BeTrue();

        exception.Should().BeOfType<InvalidOperationException>();
        manifest.Summary.Should().BeEmpty();
        history.Undo();
        history.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void AddAnnotation_Should_ReplaceAnAnnotationOnItsOwnPage()
    {
        var canvas = CreateCanvas("c")
            .AddItem(new AnnotationPage("p1").AddItem(CreateImage("i1", "c")))
            .AddItem(new AnnotationPage("p2").AddItem(CreateImage("i2", "c")));
        var replacement = CreateImage("i2", "c");

        new EditHistory().Execute(EditCommands.AddAnnotation(canvas, replacement));

        canvas.Items.Cast<AnnotationPage>().Select(x => x.Items.Single().Id).Should().Equal("i1", "i2");
        ((AnnotationPage)canvas.Items.Last()).Items.Single().Should().BeSameAs(replacement);
    }

    [Fact]
    public void Commands_Should_RejectWhatDoesNotFit()
    {
        var manifest = CreateBook();
        var history = new EditHistory();

        FluentActions.Invoking(() => EditCommands.Insert(manifest, new AnnotationPage("p"))).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => EditCommands.Remove(manifest.Structures.First(), new CanvasReference("c1"))).Should().Throw<ArgumentException>().WithMessage("*RangeTree*");
        history.Invoking(x => x.Execute(EditCommands.Insert(manifest, manifest.Items.First()))).Should().Throw<InvalidOperationException>();
        history.Invoking(x => x.Execute(EditCommands.Remove(manifest, CreateCanvas("c1")))).Should().Throw<InvalidOperationException>();
        history.CanUndo.Should().BeFalse();
        manifest.HasChanges.Should().BeFalse();
    }
}
