using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Viewer.Maui.Tests;
using IIIF.Manifests.Serializer.Viewer.Tests;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Xunit;
using Behavior = IIIF.Manifests.Serializer.Properties.Behavior;
using Canvas = IIIF.Manifests.Serializer.Nodes.Canvas;
using Label = IIIF.Manifests.Serializer.Properties.Label;
using Manifest = IIIF.Manifests.Serializer.Nodes.Manifest;
using Metadata = IIIF.Manifests.Serializer.Properties.MetadataProperty.Metadata;

namespace IIIF.Manifests.Serializer.Editor.Maui.Tests;

public class PropertyPanelTests
{
    private readonly Manifest _manifest = FakeImages.CreateManifest(2);
    private readonly SelectionModel _selection = new();
    private readonly EditorDocument _document;
    private readonly PropertyPanel _panel;

    public PropertyPanelTests()
    {
        _manifest.SetLabel([new Label("Book", "en"), new Label("Buch", "de")]);
        _manifest.SetSummary([new Description("first\nsecond")]);
        _manifest.AddMetadata(new Metadata("Author", "Somebody")).AddMetadata(new Metadata("Year", "1900"));
        _manifest.SetRights(Rights.CcBy).AddBehavior(new Behavior("paged"));
        _manifest.AcceptChanges();
        _document = new EditorDocument(_manifest);
        _panel = new PropertyPanel { Inspector = new PropertyInspector(_document, _selection) };
    }

    private static List<T> Find<T>(IVisualTreeElement root)
    {
        return root.GetVisualTreeDescendants().OfType<T>().ToList();
    }

    private string[] GetTexts()
    {
        return Find<InputView>(_panel).Select(x => x.Text ?? "").ToArray();
    }

    private void Click(string description, int index = 0)
    {
        Find<Button>(_panel).Where(x => SemanticProperties.GetDescription(x) == description).ElementAt(index).SendClicked();
    }

    [Fact]
    public Task Fields_Should_ShowTheSelectedResource_WithoutChangingIt()
    {
        return UiThread.RunAsync(() =>
        {
            _panel.Details.IsVisible.Should().BeFalse();
            _panel.Heading.Text.Should().StartWith("Select");

            _selection.Select(_manifest);
            _panel.Heading.Text.Should().Be("Manifest");
            GetTexts().Should().Equal("Book", "en", "Buch", "de", "first\nsecond", "", "Author", "Somebody", "", "Year", "1900", "", Rights.CcBy.Value);
            Find<CheckBox>(_panel).Count(x => x.IsChecked).Should().Be(1);

            _selection.Select(_manifest.Items.First());
            _panel.Heading.Text.Should().Be("Canvas");
            GetTexts().Should().Equal("0", "", "");

            _selection.Select(((Canvas)_manifest.Items.First()).Items.First());
            _panel.Labels.IsVisible.Should().BeFalse("annotation pages have no properties here");

            _document.HasChanges.Should().BeFalse();
            _document.History.CanUndo.Should().BeFalse();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Typing_Should_ChangeTheDocument_AndBeOneStepPerField()
    {
        return UiThread.RunAsync(() =>
        {
            _selection.Select(_manifest);
            var fields = Find<InputView>(_panel);

            fields[0].Text = "Boo";
            fields[0].Text = "Books";
            ((IElementController)fields[0]).SetValueFromRenderer(VisualElement.IsFocusedPropertyKey, true);
            ((IElementController)fields[0]).SetValueFromRenderer(VisualElement.IsFocusedPropertyKey, false);
            fields[0].Text = "Books!";
            _manifest.Label.First().Value.Should().Be("Books!");

            _document.History.Undo();
            fields[0].Text.Should().Be("Books");
            _document.History.Undo();
            fields[0].Text.Should().Be("Book");
            _document.HasChanges.Should().BeFalse();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Buttons_Should_AddRemoveAndMoveRows()
    {
        return UiThread.RunAsync(() =>
        {
            _selection.Select(_manifest);

            Click("Remove", 1);
            _manifest.Label.Select(x => x.Value).Should().Equal("Book");

            Click("Add: Label");
            _document.History.Undo();
            GetTexts()[..4].Should().Equal("Book", "en", "Buch", "de");

            Click("Move down");
            _manifest.Metadata.Select(x => x.Label).Should().Equal("Year", "Author");
            Click("Move up");
            _manifest.Metadata.Select(x => x.Label).Should().Equal("Year", "Author");

            Click("Add: Value");
            var entry = Find<InputView>(_panel).Where(x => x.Placeholder == "Value").ElementAt(1);
            entry.Text = "1901";
            _manifest.Metadata.First().Value.Select(x => x.Value).Should().Equal("1900", "1901");

            Click("Add: Metadata");
            Find<InputView>(_panel).Last(x => x.Placeholder == "Name").Text = "Place";
            _manifest.Metadata.Select(x => x.Label).Should().Equal("Year", "Author", "Place");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Texts_Should_BeTranslated()
    {
        return UiThread.RunAsync(() =>
        {
            _selection.Select(_manifest);
            _panel.Texts = new PropertyPanelTexts { Manifest = "Manifest (de)", Summary = "Zusammenfassung" };

            _panel.Heading.Text.Should().Be("Manifest (de)");
            Find<Microsoft.Maui.Controls.Label>(_panel).Should().Contain(x => x.Text == "Zusammenfassung");
            GetTexts()[0].Should().Be("Book");
            return Task.CompletedTask;
        });
    }
}
