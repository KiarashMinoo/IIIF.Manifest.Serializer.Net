using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.ChangeTracking;
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties.MetadataProperty;
using IIIF.Manifests.Serializer.Validation;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests.Editor;

public class EditorDocumentTests
{
    private static Manifest CreateManifest()
    {
        var manifest = new Manifest("m", new Label("Book"));
        for (var i = 1; i <= 3; i++) manifest.AddItem(new Canvas($"c{i}", new Label($"{i}"), 200, 100).AddAnnotation(new Annotation($"i{i}", new ImageResource($"i{i}.jpg", "image/jpeg"), $"c{i}")));
        manifest.ClearChanges();
        return manifest;
    }

    private static void SetLabel(EditorDocument document, string text)
    {
        document.History.Execute(EditCommands.SetLabel((Manifest)document.Resource, [new Label(text)]), true);
    }

    [Fact]
    public async Task SaveAsync_Should_WriteTheDocument_AndMakeItClean()
    {
        using var document = new EditorDocument(CreateManifest());
        string? written = null;
        document.Writer = (json, _) =>
        {
            written = json;
            return Task.CompletedTask;
        };
        var changes = new List<string?>();
        document.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        document.SaveCommand.CanExecute(null).Should().BeFalse();

        SetLabel(document, "New");
        document.SaveCommand.CanExecute(null).Should().BeTrue();
        await document.SaveAsync();
        written.Should().Be(document.Serialize()).And.Contain("New");
        document.HasChanges.Should().BeFalse();
        document.SaveCommand.CanExecute(null).Should().BeFalse();
        changes.Where(x => x == nameof(document.HasChanges)).Should().HaveCount(2);

        // Undoing goes past the saved state, and redoing back to it.
        SetLabel(document, "Newer");
        document.History.Undo();
        document.HasChanges.Should().BeFalse();
        document.History.Undo();
        document.HasChanges.Should().BeTrue();
        document.History.Redo();
        document.HasChanges.Should().BeFalse();
    }

    // What the sample applications do.
    [Theory]
    [InlineData(IiifPresentationVersion.V2_1)]
    [InlineData(IiifPresentationVersion.V3_0)]
    public async Task SaveAsync_Should_WriteAFile_ThatCanBeOpenedAndEditedAgain(IiifPresentationVersion version)
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, IiifSerializer.Serialize(CreateManifest(), new IiifSerializerOptions(version)));

            using (var document = await OpenAsync())
            {
                var manifest = (Manifest)document.Resource;
                document.HasChanges.Should().BeFalse();
                document.History.Execute(EditCommands.Move(manifest, manifest.Items.Last(), 0));
                document.History.Execute(EditCommands.SetRights(manifest, Rights.CcBy));
                document.History.Execute(EditCommands.Remove(manifest, manifest.Items.Last()));
                document.History.Undo();
                await document.SaveAsync();
            }

            using var reopened = await OpenAsync();
            reopened.Version.Should().Be(version);
            var saved = (Manifest)reopened.Resource;
            saved.Items.Select(x => x.Id).Should().Equal("c3", "c1", "c2");
            saved.Rights!.Value.Should().Be(Rights.CcBy.Value);
        }
        finally
        {
            File.Delete(path);
        }

        async Task<EditorDocument> OpenAsync()
        {
            var json = await File.ReadAllTextAsync(path);
            return new EditorDocument(IiifSerializer.DeserializeManifest(json), IiifPresentationVersionDetector.Detect(json)) { Writer = (text, cancellationToken) => File.WriteAllTextAsync(path, text, cancellationToken) };
        }
    }

    [Fact]
    public async Task SaveAsync_Should_KeepTheChanges_When_WritingFails()
    {
        using var document = new EditorDocument(CreateManifest()) { Writer = (_, _) => throw new IOException("full") };
        SetLabel(document, "New");

        await document.Invoking(x => x.SaveAsync()).Should().ThrowAsync<IOException>();
        document.HasChanges.Should().BeTrue();
        document.IsSaving.Should().BeFalse();

        Exception? failure = null;
        document.SaveFailed += (_, e) => failure = e.Exception;
        document.SaveCommand.Execute(null);
        failure.Should().BeOfType<IOException>();
        document.SaveCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task SaveAsync_Should_LeaveTheDocumentChanged_When_ItIsEditedMeanwhile()
    {
        var writing = new TaskCompletionSource<bool>();
        using var document = new EditorDocument(CreateManifest()) { Writer = (_, _) => writing.Task };
        SetLabel(document, "New");

        var saving = document.SaveAsync();
        document.IsSaving.Should().BeTrue();
        document.SaveCommand.CanExecute(null).Should().BeFalse();
        await document.Invoking(x => x.SaveAsync()).Should().ThrowAsync<InvalidOperationException>();
        SetLabel(document, "Newer");
        writing.SetResult(true);
        await saving;
        document.HasChanges.Should().BeTrue();

        // Back to what was opened, which isn't what the file has now.
        document.History.Undo();
        document.History.Undo();
        document.HasChanges.Should().BeTrue();

        await document.SaveAsync();
        document.HasChanges.Should().BeFalse();
    }

    [Fact]
    public void Issues_Should_NameTheResource_AndFollowTheDocumentAndTheVersion()
    {
        var manifest = CreateManifest()
            .SetStart(new AnnotationTarget("c1"))
            .AddStructure(new Structure("r1").AddCanvasReference("c1").AddItem(new Structure("r2").AddBehavior(Behavior.Paged).AddBehavior(Behavior.FacingPages)));
        using var document = new EditorDocument(manifest);
        document.IsValid.Should().BeTrue();
        document.Issues.Single().Resource.Id.Should().Be("r2");

        var canvas = (Canvas)manifest.Items.Last();
        document.History.Execute(EditCommands.AddBehavior(canvas, Behavior.Paged));
        document.History.Execute(EditCommands.Move(manifest, canvas, 0));
        var issue = document.Issues.Single(x => x.Resource == canvas);
        issue.Property.Should().Be("behavior");
        issue.Severity.Should().Be(IiifValidationSeverity.Warning);

        document.Version = IiifPresentationVersion.V2_1;
        document.Issues.Should().Contain(x => x.Resource == manifest && x.Property == "start");
        document.Serialize().Should().Contain("sequences");
        document.Serialize(IiifPresentationVersion.V3_0).Should().NotContain("sequences");
    }

    [Fact]
    public void SerializeChanges_Should_ContainWhatChanged_AndNotCountAsSaved()
    {
        var manifest = CreateManifest().AddMetadata(new Metadata("Year", "1900"));
        manifest.ClearChanges();
        using var document = new EditorDocument(manifest);
        document.History.Execute(EditCommands.Remove(manifest, manifest.Items.First()));
        document.History.Execute(EditCommands.Remove(((Canvas)manifest.Items.Last()).Items.First(), ((AnnotationPage)((Canvas)manifest.Items.Last()).Items.First()).Items.First()));
        document.History.Execute(EditCommands.InsertMetadata(manifest, new Metadata("Place", "Rome")));

        var json = JObject.Parse(document.SerializeChanges());
        json["items"]!.Select(x => (string?)x["id"]).Should().Equal("c3");
        json["metadata"]!.Should().HaveCount(2);
        json["structures"].Should().BeNull();
        document.GetChangeSet().Changes.Should().Contain(x => x.Kind == IiifChangeKind.CollectionItemRemoved && x.Path == "Items[0]");
        document.HasChanges.Should().BeTrue();
    }

    [Fact]
    public void Collections_Should_BeSaved_ButNotTheirChangesAlone()
    {
        using var document = new EditorDocument(new Collection("c", new Label("Books")));

        document.Serialize().Should().Contain("Collection");
        document.Invoking(x => x.SerializeChanges()).Should().Throw<NotSupportedException>();
        document.Invoking(x => x.GetChangeSet()).Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void Issues_Should_OnlyChangeOncePerStep_ButFollowChangesPastTheHistory()
    {
        var manifest = CreateManifest().AddMetadata(new Metadata("Year", "1900"));
        manifest.ClearChanges();
        using var document = new EditorDocument(manifest);
        var counts = new List<int>();
        document.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(document.Issues)) counts.Add(document.Issues.Count);
        };

        // Each would have a state in between that nobody asked for.
        document.History.Execute(EditCommands.ReplaceMetadata(manifest, manifest.Metadata.First(), new Metadata("Year", "1901")));
        document.History.Execute(EditCommands.Group(
            EditCommands.AddBehavior(manifest, Behavior.FacingPages),
            EditCommands.RemoveBehavior(manifest, Behavior.FacingPages)));
        document.Invoking(x => x.History.Execute(EditCommands.Group(
            EditCommands.AddBehavior(manifest, Behavior.FacingPages),
            EditCommands.Insert(manifest, manifest.Items.First())))).Should().Throw<InvalidOperationException>();
        counts.Should().OnlyContain(x => x == 0);
        document.Issues.Should().BeEmpty();
        document.HasChanges.Should().BeTrue();

        manifest.AddBehavior(Behavior.FacingPages);
        document.Issues.Should().ContainSingle();
    }
}
