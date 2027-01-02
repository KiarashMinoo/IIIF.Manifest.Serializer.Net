using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties.MetadataProperty;
using IIIF.Manifests.Serializer.Properties.MetadataProperty.MetadataValue;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Validation;

namespace IIIF.Manifests.Serializer.Tests.Editor;

public class PropertyInspectorTests
{
    private readonly SelectionModel _selection = new();

    private static Manifest CreateManifest()
    {
        var manifest = new Manifest("m", new Label("Book", "en"))
            .AddItem(new Canvas("c1", new Label("1"), 200, 100).AddAnnotation(new Annotation("i1", new ImageResource("i1.jpg", "image/jpeg").SetHeight(200).SetWidth(100), "c1")))
            .AddItem(new Canvas("c2", new Label("2"), 200, 100))
            .AddMetadata(new Metadata("Author", "A", "en").AddValue("B", "de"))
            .AddMetadata(new Metadata("Year", "1900"))
            .AddStructure(new Structure("r1", new Label("Chapter")).AddCanvasReference("c2").AddItem(new Structure("r2", new Label("Section"))));
        manifest.ClearChanges();
        return manifest;
    }

    private PropertyInspector Inspect(EditorDocument document, IBaseItem? item = null, SelectionModel? selection = null)
    {
        selection ??= _selection;
        selection.Select(item ?? document.Resource);
        return new PropertyInspector(document, selection);
    }

    private static IEnumerable<(string, string?)> Texts(TextList list)
    {
        return list.Rows.Select(x => (x.Text, x.Language));
    }

    private static IBaseItem FindResource(IBaseItem document, string type)
    {
        return type switch
        {
            "Canvas" => ((Manifest)document).Items.First(),
            "Range" => ((Manifest)document).Structures.First().Items.OfType<Structure>().First(),
            _ => document
        };
    }

    [Theory]
    [InlineData("Manifest")]
    [InlineData("Collection")]
    [InlineData("Canvas")]
    [InlineData("Range")]
    public void Edits_Should_SurviveSavingAndOpening_AndBeUndone(string type)
    {
        var resource = type == "Collection" ? (IBaseItem)new Collection("c", new Label("Books")) : CreateManifest();
        using var document = resource is Manifest manifest ? new EditorDocument(manifest) : new EditorDocument((Collection)resource);
        document.Resource.As<IIIF.Manifests.Serializer.ChangeTracking.IIiifChangeTrackable>().ClearChanges();
        var before = document.Serialize();
        using var inspector = Inspect(document, FindResource(resource, type));
        inspector.CanEditDetails.Should().BeTrue();

        inspector.Label.Add("Livre", "fr");
        inspector.Summary.Add("About it", "en");
        inspector.Summary.Add("Darüber", "de");
        inspector.Rights = "https://example.org/rights";
        inspector.RequiredStatementLabel.Add("Held by", "en");
        inspector.RequiredStatementLabel.Add("Bestand von", "de");
        inspector.RequiredStatementValue.Add("A library", "en");
        inspector.RequiredStatementValue.Add("Eine Bibliothek", "de");
        var row = inspector.Metadata.Add();
        row.Label = "Place";
        row.Values.Rows[0].Text = "Rom";
        row.Values.Rows[0].Language = "de";
        row.Values.Add("Rome", "en");
        inspector.Behaviors.First(x => x.Value == "auto-advance").IsSelected = true;
        document.HasChanges.Should().BeTrue();

        var json = document.Serialize();
        IBaseItem opened = type == "Collection" ? IiifSerializer.DeserializeCollection(json) : IiifSerializer.DeserializeManifest(json);
        using var openedDocument = opened is Manifest openedManifest ? new EditorDocument(openedManifest) : new EditorDocument((Collection)opened);
        using var openedInspector = Inspect(openedDocument, FindResource(opened, type), new SelectionModel());
        Texts(openedInspector.Label).Should().Equal(Texts(inspector.Label)).And.HaveCount(2);
        Texts(openedInspector.Summary).Should().Equal(("About it", "en"), ("Darüber", "de"));
        openedInspector.Rights.Should().Be("https://example.org/rights");
        Texts(openedInspector.RequiredStatementLabel).Should().Equal(("Held by", "en"), ("Bestand von", "de"));
        Texts(openedInspector.RequiredStatementValue).Should().Equal(("A library", "en"), ("Eine Bibliothek", "de"));
        openedInspector.Metadata.Rows.Last().Label.Should().Be("Place");
        Texts(openedInspector.Metadata.Rows.Last().Values).Should().Equal(("Rom", "de"), ("Rome", "en"));
        openedInspector.Behaviors.Where(x => x.IsSelected).Select(x => x.Value).Should().Equal("auto-advance");
        openedDocument.Serialize().Should().Be(json);

        while (document.History.Undo())
        {
        }

        document.Serialize().Should().Be(before);
        document.HasChanges.Should().BeFalse();
    }

    [Fact]
    public void MetadataRow_Should_KeepTheLanguagesOfTheLabel()
    {
        var manifest = new Manifest("m", new Label("Book")).AddMetadata(new Metadata([new Label("Author", "en"), new Label("Autor", "de")], [new MetadataValue("A")]));
        using var document = new EditorDocument(manifest);
        using var inspector = Inspect(document);
        var row = inspector.Metadata.Rows.Single();

        row.Values.Rows[0].Text = "B";
        row.Label = "Writer";

        manifest.Metadata.Single().Labels.Select(x => (x.Value, x.Language)).Should().Equal(("Writer", "en"), ("Autor", "de"));
        manifest.Metadata.Single().Value.Single().Value.Should().Be("B");
    }

    [Fact]
    public void Typing_Should_KeepTheRow_AndBeOneStep()
    {
        var manifest = CreateManifest();
        using var document = new EditorDocument(manifest);
        using var inspector = Inspect(document);
        var label = inspector.Label.Rows[0];
        var author = inspector.Metadata.Rows[0];
        var added = inspector.Metadata.Add();

        foreach (var text in new[] { "", "N", "Ne", "New" }) label.Text = text;
        inspector.Label.Rows.Should().Equal(label);
        manifest.Label.Single().Value.Should().Be("New");
        manifest.Label.Single().Language.Should().Be("en");
        inspector.EndEdit();
        foreach (var text in new[] { "W", "Wr", "Writer" }) author.Label = text;
        inspector.EndEdit();
        foreach (var text in new[] { "P", "Pl", "Place" }) added.Label = text;
        added.Values.Rows[0].Text = "Rome";
        inspector.Metadata.Rows.Should().HaveCount(3).And.HaveElementAt(0, author).And.HaveElementAt(2, added);
        manifest.Metadata.Select(x => x.Label).Should().Equal("Writer", "Year", "Place");
        manifest.Metadata.First().Value.Should().HaveCount(2);

        document.History.Undo();
        inspector.Metadata.Rows.Should().HaveCount(2);
        document.History.Undo();
        author.Label.Should().Be("Author");
        inspector.Metadata.Rows[0].Should().BeSameAs(author);
        document.History.Undo();
        label.Text.Should().Be("Book");
        document.History.CanUndo.Should().BeFalse();
        document.HasChanges.Should().BeFalse();
    }

    [Fact]
    public void RowsWithoutText_Should_NotBeStored_ButStay()
    {
        var manifest = CreateManifest();
        using var document = new EditorDocument(manifest);
        using var inspector = Inspect(document);

        var row = inspector.Summary.Add();
        row.Language = "en";
        inspector.Metadata.Add();
        inspector.RequiredStatementLabel.Add();
        inspector.Rights = " ";
        document.History.CanUndo.Should().BeFalse();
        document.HasChanges.Should().BeFalse();

        inspector.Label.Rows[0].Text = "";
        manifest.Label.Should().BeEmpty();
        inspector.Label.Rows.Should().ContainSingle();
        inspector.Summary.Rows.Should().Equal(row);
        inspector.Metadata.Rows.Should().HaveCount(3);
        inspector.Issues.Should().Contain(x => x.Property == "label" && x.Severity == IiifValidationSeverity.Error);
        document.IsValid.Should().BeFalse();

        document.History.Undo();
        inspector.Label.Rows.Single().Text.Should().Be("Book");
        document.IsValid.Should().BeTrue();
    }

    [Fact]
    public void RequiredStatement_Should_BeReportedUntilItIsComplete_AndRemovedWithItsLastText()
    {
        var manifest = CreateManifest();
        using var document = new EditorDocument(manifest);
        using var inspector = Inspect(document, manifest.Structures.First().Items.OfType<Structure>().First());

        var label = inspector.RequiredStatementLabel.Add("Held by");
        var issue = inspector.Issues.Should().ContainSingle().Subject;
        issue.Property.Should().Be("requiredStatement.value");
        issue.Resource.Should().BeSameAs(inspector.Resource);

        var value = inspector.RequiredStatementValue.Add("A library");
        inspector.Issues.Should().BeEmpty();

        inspector.RequiredStatementLabel.Remove(label);
        inspector.RequiredStatementValue.Remove(value);
        ((Structure)inspector.Resource!).RequiredStatement.Should().BeNull();
    }

    [Fact]
    public void Metadata_Should_BeMovedAndRemoved_NextToEmptyRows()
    {
        var manifest = CreateManifest();
        using var document = new EditorDocument(manifest);
        using var inspector = Inspect(document);
        var (author, year, empty) = (inspector.Metadata.Rows[0], inspector.Metadata.Rows[1], inspector.Metadata.Add());

        inspector.Metadata.Move(empty, 0);
        document.History.CanUndo.Should().BeFalse();
        inspector.Metadata.Move(author, 2);
        inspector.Metadata.Rows.Should().Equal(empty, year, author);
        manifest.Metadata.Select(x => x.Label).Should().Equal("Year", "Author");

        empty.Label = "First";
        manifest.Metadata.Select(x => x.Label).Should().Equal("First", "Year", "Author");
        inspector.Metadata.Remove(year);
        manifest.Metadata.Select(x => x.Label).Should().Equal("First", "Author");

        while (document.History.Undo())
        {
        }

        inspector.Metadata.Rows.Select(x => x.Label).Should().Equal("Author", "Year");
        document.HasChanges.Should().BeFalse();
    }

    [Theory]
    [InlineData(IiifPresentationVersion.V2_1)]
    [InlineData(IiifPresentationVersion.V3_0)]
    public void Behaviors_Should_ReplaceTheViewingHintOfA2xDocument(IiifPresentationVersion version)
    {
        var manifest = IiifSerializer.DeserializeManifest(
            """{"@context":"http://iiif.io/api/presentation/2/context.json","@id":"m","@type":"sc:Manifest","label":"Book","viewingHint":"paged","sequences":[]}""");
        using var document = new EditorDocument(manifest, version);
        using var inspector = Inspect(document);
        var before = document.Serialize();
        BehaviorOption Option(string value) => inspector.Behaviors.Single(x => x.Value == value);
        Option("paged").IsSelected.Should().BeTrue();

        Option("auto-advance").IsSelected = true;
        manifest.Behavior.Select(x => x.Value).Should().Equal("paged", "auto-advance");
        document.Serialize().Should().Contain("paged");

        Option("paged").IsSelected = false;
        document.Serialize().Should().NotContain("paged");
        Option("auto-advance").IsSelected = false;
        inspector.Behaviors.Should().OnlyContain(x => !x.IsSelected);

        while (document.History.Undo())
        {
        }

        Option("paged").IsSelected.Should().BeTrue();
        document.Serialize().Should().Be(before);
        document.HasChanges.Should().BeFalse();

        Option("paged").IsSelected = false;
        document.Serialize().Should().NotContain("paged");
    }

    [Fact]
    public void Behaviors_Should_IncludeInvalidOnes_OnlyIfTheDocumentHasThem()
    {
        var manifest = CreateManifest().AddBehavior(Behavior.NonPaged);
        using var document = new EditorDocument(manifest);
        using var inspector = Inspect(document);

        var option = inspector.Behaviors.Single(x => !x.IsValid);
        option.Value.Should().Be("non-paged");
        option.IsSelected.Should().BeTrue();
        inspector.Issues.Should().ContainSingle(x => x.Property == "behavior");

        option.IsSelected = false;
        inspector.Issues.Should().BeEmpty();
    }

    [Fact]
    public void Resource_Should_FollowTheSelection()
    {
        var manifest = CreateManifest();
        using var document = new EditorDocument(manifest);
        using var inspector = Inspect(document);
        var row = inspector.Label.Rows[0];

        _selection.Select(manifest.Structures.First().Items.First()); // an entry of a range
        inspector.Resource.Should().BeSameAs(manifest.Items.Last());
        row.Text = "written by a control that still shows the manifest";
        document.History.CanUndo.Should().BeFalse();

        _selection.Select(((Canvas)manifest.Items.First()).Items.First());
        inspector.Resource.Should().BeNull();
        inspector.CanEdit.Should().BeFalse();
        inspector.Label.Rows.Should().BeEmpty();
        inspector.Behaviors.Should().BeEmpty();
        ((Action)(() => inspector.Label.Add("x"))).Should().Throw<InvalidOperationException>();
        ((Action)(() => inspector.Metadata.Add())).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ItemsOfACollection_Should_OnlyHaveALabel()
    {
        var manifest = CreateManifest();
        var collection = new Collection("c", new Label("Books")).AddItem(manifest);
        using var document = new EditorDocument(collection);
        using var inspector = Inspect(document, manifest);

        inspector.CanEdit.Should().BeTrue();
        inspector.CanEditDetails.Should().BeFalse();
        inspector.Metadata.Rows.Should().BeEmpty();
        inspector.Rights = "ignored";
        manifest.Rights.Should().BeNull();
        inspector.Label.Rows[0].Text = "New";
        document.Serialize().Should().Contain("New");

        _selection.Select(manifest.Items.First());
        inspector.Resource.Should().BeNull();
    }

    [Theory]
    [InlineData("first\nsecond", "first\rsecond")]
    [InlineData("first\nsecond", "first\r\nsecond")]
    [InlineData("first\r\nsecond", "first\rsecond")]
    public void LineBreaks_Should_StayAsTheyAre_WhenATextBoxReplacesThem(string stored, string shown)
    {
        var manifest = CreateManifest().AddSummary(new Description(stored)).AddMetadata(new Metadata(stored, "value"));
        manifest.ClearChanges();
        using var document = new EditorDocument(manifest);
        using var inspector = Inspect(document);

        inspector.Summary.Rows[0].Text = shown;
        inspector.Metadata.Rows[^1].Label = shown;
        document.HasChanges.Should().BeFalse();
        document.History.CanUndo.Should().BeFalse();

        inspector.Summary.Rows[0].Text = shown + "\r";
        manifest.Summary.Single().Value.Should().Be("first\nsecond\n");
        document.History.Undo();
        manifest.Summary.Single().Value.Should().Be(stored);
    }

    [Fact]
    public void ControlsThatWriteBack_Should_NotDisturb()
    {
        var manifest = CreateManifest();
        using var document = new EditorDocument(manifest);
        using var inspector = Inspect(document);
        var label = inspector.Label.Rows[0];
        var author = inspector.Metadata.Rows[0];
        label.PropertyChanged += (_, _) => label.Text = label.Text.ToUpperInvariant();
        ((INotifyPropertyChanged)inspector).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(inspector.Rights)) inspector.Rights = inspector.Rights;
        };
        author.PropertyChanged += (_, _) => author.Label = author.Label;

        document.History.Execute(EditCommands.SetLabel(manifest, [new Label("Other", "en")]));
        document.History.Execute(EditCommands.SetRights(manifest, new Rights("https://example.org/")));
        author.Label = "Writer";

        label.Text.Should().Be("Other");
        manifest.Label.Single().Value.Should().Be("Other");
        manifest.Metadata.First().Label.Should().Be("Writer");
    }
}
