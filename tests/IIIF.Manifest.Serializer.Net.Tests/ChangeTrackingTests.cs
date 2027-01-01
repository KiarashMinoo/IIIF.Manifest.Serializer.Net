using System.Linq;
using IIIF.Manifests.Serializer.ChangeTracking;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.MetadataProperty;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Shared.Trackable.Collections;
using IIIF.Manifests.Serializer.Shared.Trackable.Notifications;
using IIIF.Manifests.Serializer.Shared.Trackable.Objects;

namespace IIIF.Manifests.Serializer.Tests;

/// <summary>
///     Issue #23 ("SDK Change Tracking"): an EF Core-style change tracker over the whole object
///     graph, generic on <see cref="TrackableObject{TTrackableObject}" /> - see
///     <c>docs/CHANGE_TRACKING.md</c> for the design (pull-based diffing over the pre-existing
///     Original/Modified value pair every property already tracks, rather than an explicit
///     parent-attachment/event-bubbling design).
/// </summary>
public class ChangeTrackingTests
{
    [Fact]
    public void PropertyChange_Should_BeReportedAsModified()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Old title"));
        manifest.ClearChanges();

        manifest.SetLabel([new Label("New title")]);

        manifest.HasChanges.Should().BeTrue();
        manifest.GetChanges().Should().Contain(x => x.Kind == IiifChangeKind.Modified && x.PropertyName == nameof(Manifest.Label));
    }

    [Fact]
    public void SettingAnEquivalentValue_Should_NotCreateAChangeEntry_When_TheValueIsTheSame()
    {
        // A scalar property (not a collection - collection-valued properties are always re-wrapped
        // in a fresh BindingList on every assignment, even when passed the same reference back, so
        // "equivalent value, no change" isn't observable at the collection-property level).
        var canvas = new Canvas("https://example.org/canvas/1", new Label("p1"), 1000, 800);
        canvas.ClearChanges();

        canvas.SetHeight(1000); // same value as construction

        canvas.HasChanges.Should().BeFalse();
        canvas.GetChanges().Should().BeEmpty();
    }

    [Fact]
    public void GetChanges_Should_CaptureOriginalAndCurrentValues()
    {
        var canvas = new Canvas("https://example.org/canvas/1", new Label("p1"), 1000, 800);
        canvas.ClearChanges();

        canvas.SetHeight(2000);

        var entry = canvas.GetChanges().Single(x => x.PropertyName == nameof(Canvas.Height));
        entry.OriginalValue.Should().Be(1000);
        entry.CurrentValue.Should().Be(2000);
    }

    [Fact]
    public void PropertyChanging_And_PropertyChanged_Should_BothFire()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Old"));
        var changingFired = false;
        var changedFired = false;
        manifest.PropertyChanging += (_, e) =>
        {
            if (e.PropertyName == nameof(Manifest.Label)) changingFired = true;
        };
        manifest.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Manifest.Label)) changedFired = true;
        };

        manifest.SetLabel([new Label("New")]);

        changingFired.Should().BeTrue();
        changedFired.Should().BeTrue();
    }

    [Fact]
    public void CollectionAdd_Should_BeReportedAsCollectionItemAdded()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        manifest.ClearChanges();

        var canvas = new Canvas("https://example.org/canvas/1", new Label("Page 1"), 100, 100);
        manifest.AddItem(canvas);

        manifest.HasChanges.Should().BeTrue();
        manifest.GetChanges().Should().ContainSingle(x => x.Kind == IiifChangeKind.CollectionItemAdded && x.Path == "Items[0]" && x.CurrentValue == canvas);
    }

    [Fact]
    public void CollectionRemove_Should_BeReportedAsCollectionItemRemoved()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        var canvas = new Canvas("https://example.org/canvas/1", new Label("Page 1"), 100, 100);
        manifest.AddItem(canvas);
        manifest.ClearChanges();

        manifest.RemoveItem(canvas);

        manifest.HasChanges.Should().BeTrue();
        manifest.GetChanges().Should().ContainSingle(x => x.Kind == IiifChangeKind.CollectionItemRemoved && x.OriginalValue == canvas);
    }

    [Fact]
    public void Reordering_Should_BeReportedForTheCollection_HoweverItIsDone()
    {
        foreach (var replace in new[] { false, true })
        {
            var manifest = new Manifest("https://example.org/manifest", new Label("Book"))
                .AddItem(new Canvas("1", new Label("1"), 100, 100))
                .AddItem(new Canvas("2", new Label("2"), 100, 100));
            manifest.ClearChanges();

            if (replace) manifest.SetItems(manifest.Items.Reverse().ToList());
            else manifest.MoveItem(0, 1);

            manifest.Items.Select(x => x.Id).Should().Equal("2", "1");
            manifest.HasChanges.Should().BeTrue();
            manifest.GetChanges().Should().ContainSingle().Which.Should().Match<IiifChangeEntry>(x => x.Path == "Items" && x.Kind == IiifChangeKind.Modified);
        }
    }

    [Fact]
    public void Insert_Should_BubbleLaterChangesToTheParent()
    {
        var range = new Structure("b", new Label("b"));
        var manifest = new Manifest("https://example.org/manifest", new Label("Book")).AddStructure(new Structure("a", new Label("a")));
        manifest.InsertStructure(0, range);
        manifest.Structures.Select(x => x.Id).Should().Equal("b", "a");
        manifest.MoveStructure(0, 1);
        manifest.ClearChanges();
        string? raised = null;
        manifest.PropertyChanged += (_, e) => raised = e.PropertyName;

        range.InsertItem(0, new CanvasReference("c"));

        raised.Should().Be(nameof(Manifest.Structures));
        manifest.GetChanges().Should().ContainSingle(x => x.Path == "Structures[1].Items[0]");
    }

    [Fact]
    public void ChildPropertyChange_Should_BubbleToParent_ThroughACollection()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        var canvas = new Canvas("https://example.org/canvas/1", new Label("Page 1"), 1000, 800);
        manifest.AddItem(canvas);
        manifest.ClearChanges();

        canvas.SetLabel([new Label("Updated Page 1")]);

        manifest.HasChanges.Should().BeTrue();
        manifest.GetChanges().Should().Contain(x => x.Path == "Items[0].Label");
    }

    [Fact]
    public void ChildPropertyChange_Should_BubbleToParent_ThroughAHeightChange()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        var canvas = new Canvas("https://example.org/canvas/1", new Label("Page 1"), 1000, 800);
        manifest.AddItem(canvas);
        manifest.ClearChanges();

        canvas.SetHeight(2000);

        manifest.HasChanges.Should().BeTrue();
        manifest.GetChanges().Should().Contain(x => x.Path == "Items[0].Height");
    }

    [Fact]
    public void ClearChanges_Should_ResetHasChanges_ToFalse()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Old"));
        manifest.SetLabel([new Label("Updated")]);
        manifest.HasChanges.Should().BeTrue();

        manifest.ClearChanges();

        manifest.HasChanges.Should().BeFalse();
        manifest.GetChanges().Should().BeEmpty();
    }

    [Fact]
    public void ClearChanges_Should_RecurseIntoChildrenInsideCollections()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        var canvas = new Canvas("https://example.org/canvas/1", new Label("Page 1"), 1000, 800);
        manifest.AddItem(canvas);
        canvas.SetHeight(2000);
        manifest.HasChanges.Should().BeTrue();

        manifest.ClearChanges();

        manifest.HasChanges.Should().BeFalse();
        canvas.HasChanges.Should().BeFalse();

        // Future changes on the same child are still tracked normally after a clear.
        canvas.SetHeight(3000);
        manifest.HasChanges.Should().BeTrue();
    }

    [Fact]
    public void AcceptChanges_Should_BehaveIdenticallyToClearChanges()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Old"));
        manifest.SetLabel([new Label("Updated")]);

        manifest.AcceptChanges();

        manifest.HasChanges.Should().BeFalse();
    }

    [Fact]
    public void DeserializedManifest_Should_StartClean()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        manifest.AddItem(new Canvas("https://example.org/canvas/1", new Label("Page 1"), 100, 100));
        var json = IiifSerializer.Serialize(manifest);

        var deserialized = IiifSerializer.DeserializeManifest(json);

        deserialized.HasChanges.Should().BeFalse();
        deserialized.GetChanges().Should().BeEmpty();
    }

    [Fact]
    public void NoInfiniteRecursion_When_TheSameChildIsReferencedTwice()
    {
        // Reference the same Canvas object twice within items (an unusual but not impossible
        // construction) - the visited-set cycle guard must prevent double-walking/looping.
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        var canvas = new Canvas("https://example.org/canvas/1", new Label("Page 1"), 100, 100);
        manifest.AddItem(canvas);
        manifest.AddItem(canvas);
        manifest.ClearChanges();

        canvas.SetHeight(500);

        var act = () => manifest.GetChanges();
        act.Should().NotThrow();
        manifest.HasChanges.Should().BeTrue();
    }

    [Fact]
    public void ChangedManifest_Should_ContainOnlyTheChangedTopLevelProperty()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        manifest.AddItem(new Canvas("https://example.org/canvas/1", new Label("Page 1"), 100, 100));
        manifest.ClearChanges();

        manifest.SetRights(Rights.CcBy);

        var changedOnly = manifest.GetChangedManifest();

        changedOnly.Id.Should().Be(manifest.Id);
        changedOnly.Rights.Should().Be(Rights.CcBy);
        changedOnly.Items.Should().BeEmpty("no canvas changed, only the rights property");
    }

    [Fact]
    public void ChangedManifest_Should_ContainOnlyTheChangedChildCanvas()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        var unchangedCanvas = new Canvas("https://example.org/canvas/unchanged", new Label("Page 1"), 100, 100);
        var changedCanvas = new Canvas("https://example.org/canvas/changed", new Label("Page 2"), 100, 100);
        manifest.AddItem(unchangedCanvas);
        manifest.AddItem(changedCanvas);
        manifest.ClearChanges();

        changedCanvas.SetLabel([new Label("Updated Page 2")]);

        var changedOnly = manifest.GetChangedManifest();
        var json = IiifSerializer.Serialize(changedOnly);

        changedOnly.Items.Should().ContainSingle();
        json.Should().Contain("Updated Page 2");
        json.Should().NotContain("canvas/unchanged");
    }

    [Fact]
    public void ChangedManifest_Should_ContainANewlyAddedCanvas()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        manifest.AddItem(new Canvas("https://example.org/canvas/1", new Label("Page 1"), 100, 100));
        manifest.ClearChanges();

        var newCanvas = new Canvas("https://example.org/canvas/2", new Label("Page 2"), 100, 100);
        manifest.AddItem(newCanvas);

        var changedOnly = manifest.GetChangedManifest();

        changedOnly.Items.Should().ContainSingle().Which.Should().BeSameAs(newCanvas);
    }

    [Fact]
    public void ChangeSet_Should_ReportRemovals_ThatTheChangedManifestCannotRepresent()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        var canvas = new Canvas("https://example.org/canvas/1", new Label("Page 1"), 100, 100);
        manifest.AddItem(canvas);
        manifest.ClearChanges();

        manifest.RemoveItem(canvas);

        var changeSet = manifest.GetChangeSet();

        changeSet.RootId.Should().Be(manifest.Id);
        changeSet.RootType.Should().Be("Manifest");
        changeSet.Changes.Should().ContainSingle(x => x.Kind == IiifChangeKind.CollectionItemRemoved);
        // The removal is real information in Changes, but a valid IIIF Manifest cannot express
        // "this canvas used to be here" - ChangedManifest has no way to represent it.
        changeSet.ChangedManifest!.Items.Should().BeEmpty();
    }

    [Fact]
    public void SerializeChangedOnly_Should_ProduceTheSameJsonAsSerializingGetChangedManifest()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        manifest.ClearChanges();
        manifest.SetRights(Rights.CcBy);

        var direct = IiifSerializer.Serialize(manifest.GetChangedManifest());
        var viaHelper = IiifSerializer.SerializeChangedOnly(manifest);

        viaHelper.Should().Be(direct);
    }

    [Fact]
    public void FullSerialize_Should_RemainUnaffected_ByChangeTrackingState()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        manifest.AddItem(new Canvas("https://example.org/canvas/1", new Label("Page 1"), 100, 100));
        manifest.ClearChanges();

        var beforeAnyChange = IiifSerializer.Serialize(manifest);
        manifest.SetRights(Rights.CcBy);
        var afterAChange = IiifSerializer.Serialize(manifest);

        // Full Serialize always reflects live state and is unaffected by tracking/clearing -
        // the only difference here is the rights value that was actually set, not any
        // tracking-related side effect.
        afterAChange.Should().Contain("rights");
        beforeAnyChange.Should().NotContain("rights");
    }

    [Fact]
    public void ExtensionObjectChange_Should_Bubble_ThroughNavPlace()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Map"));
        manifest.SetNavPlace(new Extensions.NavPlace("https://example.org/navplace"));
        manifest.ClearChanges();

        manifest.NavPlace!.AddFeature(new Extensions.Feature("https://example.org/feature/1"));

        manifest.HasChanges.Should().BeTrue();
    }

    [Fact]
    public void AddThenRemoveSameCollectionItem_Should_LeaveNoNetChange()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        manifest.AddItem(new Canvas("https://example.org/canvas/baseline", new Label("Baseline"), 100, 100));
        manifest.ClearChanges();
        var canvas = new Canvas("https://example.org/canvas/1", new Label("Page 1"), 100, 100);

        manifest.AddItem(canvas);
        manifest.RemoveItem(canvas);

        manifest.HasChanges.Should().BeFalse();
        manifest.GetChanges().Should().BeEmpty();
    }

    [Fact]
    public void RemovingOneDuplicateReference_Should_ReportExactlyOneRemoval()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        var canvas = new Canvas("https://example.org/canvas/1", new Label("Page 1"), 100, 100);
        manifest.AddItem(canvas);
        manifest.AddItem(canvas);
        manifest.ClearChanges();

        manifest.RemoveItem(canvas);

        manifest.Items.Should().ContainSingle().Which.Should().BeSameAs(canvas);
        manifest.GetChanges().Should().ContainSingle(x =>
            x.Kind == IiifChangeKind.CollectionItemRemoved &&
            x.OriginalValue == canvas);
    }

    [Fact]
    public void CollectionMutation_Should_ExposeCanonicalNotificationNames()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Book"));
        manifest.AddItem(new Canvas("https://example.org/canvas/1", new Label("Page 1"), 100, 100));
        manifest.ClearChanges();
        TrackableObjectPropertyChangedEventArgs? raised = null;
        manifest.TrackableObjectPropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(Manifest.Items)) raised = args;
        };

        manifest.AddItem(new Canvas("https://example.org/canvas/2", new Label("Page 2"), 100, 100));

        raised.Should().NotBeNull();
        raised!.IsCollection.Should().BeTrue();
        raised.ChangeType.Should().Be(CollectionChangeType.Added);
    }

    [Theory]
    [InlineData(IiifPresentationVersion.V2_0)]
    [InlineData(IiifPresentationVersion.V2_1)]
    [InlineData(IiifPresentationVersion.V3_0)]
    public void Serialize_ModifiedObjects_Should_NotWriteHasChanges(IiifPresentationVersion version)
    {
        var manifest = CreateModifiedManifest();

        var json = IiifSerializer.Serialize(manifest, new IiifSerializerOptions(version));

        manifest.HasChanges.Should().BeTrue();
        json.Should().Contain("https://example.org/image-service").And.NotContain(nameof(Manifest.HasChanges));
        manifest.Serialize().Should().NotContain(nameof(Manifest.HasChanges));
    }

    [Fact]
    public void Deserialize_DocumentWrittenWithHasChanges_Should_DropIt()
    {
        // Documents saved by earlier versions can still contain the leaked property.
        var service = Service.FromInfoJson("""{ "id": "https://example.org/image-service", "type": "ImageService3", "profile": "level2", "HasChanges": true }""");

        service.HasChanges.Should().BeFalse();
        service.ToInfoJson().Should().NotContain(nameof(Service.HasChanges));
    }

    private static Manifest CreateModifiedManifest()
    {
        var image = new ImageResource("https://example.org/page1.jpg", ImageFormat.Jpg)
            .AddService(new Service("http://iiif.io/api/image/3/context.json", "https://example.org/image-service", "level2"));
        var canvas = new Canvas("https://example.org/canvas/1", new Label("Page 1"), 1000, 800)
            .AddAnnotation(new Annotation("https://example.org/annotation/1", image, new AnnotationTarget("https://example.org/canvas/1")));

        return new Manifest("https://example.org/manifest", new Label("Title"))
            .AddItem(canvas)
            .SetNavPlace(new NavPlace("https://example.org/navplace").AddFeature(new Feature("https://example.org/feature/1")));
    }

    [Fact]
    public void GetChangedManifest_Should_ContainChangedListsAsAWhole()
    {
        var manifest = CreateManifestWithCanvases();
        manifest.GetChangedManifest().Metadata.Should().BeEmpty();

        manifest.AddMetadata(new Metadata("Place", "Rome"));
        manifest.Structures.First().AddItem(new CanvasReference("c2"));

        var changed = manifest.GetChangedManifest();
        changed.Metadata.Select(x => x.Label).Should().Equal("Year", "Place");
        changed.Structures.Should().ContainSingle();
        changed.Behavior.Should().BeEmpty();
        changed.Items.Should().BeEmpty();

        manifest.ClearChanges();
        manifest.AddBehavior(Behavior.Paged);
        changed = manifest.GetChangedManifest();
        changed.Behavior.Should().ContainSingle();
        changed.Metadata.Should().BeEmpty();
        changed.Structures.Should().BeEmpty();
    }

    [Fact]
    public void GetChangedManifest_Should_NotMistakeAnUnchangedCanvasForARemovedOne()
    {
        var manifest = CreateManifestWithCanvases();
        manifest.RemoveItem(manifest.Items.First());

        manifest.GetChangedManifest().Items.Should().BeEmpty();
        manifest.GetChangeSet().Changes.Should().Contain(x => x.Kind == IiifChangeKind.CollectionItemRemoved);
    }

    [Fact]
    public void GetChangedManifest_Should_ContainACanvasFromWhichSomethingWasRemoved()
    {
        var manifest = CreateManifestWithCanvases();
        var page = (AnnotationPage)((Canvas)manifest.Items.Last()).Items.Single();
        page.RemoveItem(page.Items.Single());

        manifest.GetChangedManifest().Items.Select(x => x.Id).Should().Equal("c3");
    }

    private static Manifest CreateManifestWithCanvases()
    {
        var manifest = new Manifest("m", new Label("Book")).AddMetadata(new Metadata("Year", "1900")).AddStructure(new Structure("r").AddItem(new CanvasReference("c1")));
        for (var i = 1; i <= 3; i++) manifest.AddItem(new Canvas($"c{i}", new Label("Page"), 2, 1).AddAnnotation(new Annotation($"a{i}", new ImageResource("i.jpg", "image/jpeg"), $"c{i}")));
        manifest.ClearChanges();
        return manifest;
    }
}
