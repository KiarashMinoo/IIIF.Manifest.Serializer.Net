using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Textual.Resource;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Tests;
using IIIF.Manifests.Serializer.Viewer.Wpf;
using IIIF.Manifests.Serializer.Viewer.Wpf.Tests;
using SkiaSharp;
using Xunit;
using Behavior = IIIF.Manifests.Serializer.Properties.Behavior;
using Canvas = IIIF.Manifests.Serializer.Nodes.Canvas;
using Label = IIIF.Manifests.Serializer.Properties.Label;
using Manifest = IIIF.Manifests.Serializer.Nodes.Manifest;
using Metadata = IIIF.Manifests.Serializer.Properties.MetadataProperty.Metadata;

namespace IIIF.Manifests.Serializer.Editor.Wpf.Tests;

public class PropertyPanelTests
{
    private readonly Manifest _manifest = FakeImages.CreateManifest(2);
    private readonly SelectionModel _selection = new();
    private readonly EditorDocument _document;

    public PropertyPanelTests()
    {
        _manifest.SetLabel([new Label("Book", "en"), new Label("Buch", "de")]);
        _manifest.SetSummary([new Description("first\nsecond")]);
        _manifest.AddMetadata(new Metadata("Author", "Somebody")).AddMetadata(new Metadata("Year", "1900"));
        _manifest.SetRights(Rights.CcBy).AddBehavior(new Behavior("paged"));
        _manifest.AcceptChanges();
        _document = new EditorDocument(_manifest);
    }

    private Task RunAsync(Func<PropertyPanel, Task> test)
    {
        return WpfThread.RunAsync(async () =>
        {
            var panel = new PropertyPanel { Inspector = new PropertyInspector(_document, _selection) };
            var window = new Window { Content = panel, Width = 400, Height = 800, Left = -5000, Top = -5000, ShowActivated = false, ShowInTaskbar = false };
            window.Show();
            try
            {
                await test(panel);
            }
            finally
            {
                window.Close();
            }
        });
    }

    private async Task SelectAsync(IBaseItem item)
    {
        _selection.Select(item);
        await Ui.SettleAsync();
    }

    private static TextBox[] GetFields(PropertyPanel panel)
    {
        return Ui.Find<TextBox>(panel).ToArray();
    }

    [Fact]
    public Task Fields_Should_ShowTheSelectedResource_WithoutChangingIt()
    {
        return RunAsync(async panel =>
        {
            panel.Heading.Text.Should().StartWith("Select");
            GetFields(panel).Should().BeEmpty();

            await SelectAsync(_manifest);
            panel.Heading.Text.Should().Be("Manifest");
            GetFields(panel).Select(x => x.Text).Should().Equal("Book", "en", "Buch", "de", "first\r\nsecond", "", "Author", "Somebody", "", "Year", "1900", "", Rights.CcBy.Value);
            Ui.Find<CheckBox>(panel).Count(x => x.IsChecked == true).Should().Be(1);

            await SelectAsync(_manifest.Items.First());
            panel.Heading.Text.Should().Be("Canvas");
            GetFields(panel).Select(x => x.Text).Should().Equal("0", "", "");

            await SelectAsync(((Canvas)_manifest.Items.First()).Items.First());
            GetFields(panel).Should().BeEmpty("annotation pages have no properties here");

            _document.HasChanges.Should().BeFalse();
            _document.History.CanUndo.Should().BeFalse();
        });
    }

    [Fact]
    public Task Typing_Should_ChangeTheDocument_AndBeOneStepPerField()
    {
        return RunAsync(async panel =>
        {
            await SelectAsync(_manifest);
            var field = GetFields(panel)[0];

            field.Text = "Boo";
            field.Text = "Books";
            field.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, field, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
            field.Text = "Books!";
            _manifest.Label.First().Value.Should().Be("Books!");

            _document.History.Undo();
            field.Text.Should().Be("Books");
            _document.History.Undo();
            field.Text.Should().Be("Book");
            _document.HasChanges.Should().BeFalse();
        });
    }

    [Fact]
    public Task Enter_Should_StartALine_AndKeepTheCaretThere()
    {
        return RunAsync(async panel =>
        {
            await SelectAsync(_manifest);
            var summary = GetFields(panel)[4];
            summary.Focus();
            summary.CaretIndex = "first".Length;

            System.Windows.Documents.EditingCommands.EnterParagraphBreak.Execute(null, summary);
            await Ui.SettleAsync();

            summary.Text.Should().Be("first\r\n\r\nsecond");
            summary.CaretIndex.Should().Be("first\r\n".Length);
            _manifest.Summary.Single().Value.Should().Be("first\n\nsecond");

            _document.History.Undo();
            _manifest.Summary.Single().Value.Should().Be("first\nsecond");
            GetFields(panel)[0].AcceptsReturn.Should().BeFalse("a label is usually one line");
        });
    }

    [Fact]
    public Task Buttons_Should_AddRemoveAndMoveRows()
    {
        return RunAsync(async panel =>
        {
            await SelectAsync(_manifest);

            Ui.Click(panel, "Remove", 1);
            _manifest.Label.Select(x => x.Value).Should().Equal("Book");
            _document.History.Undo();
            await Ui.SettleAsync();

            Ui.Click(panel, "Move down");
            _manifest.Metadata.Select(x => x.Label).Should().Equal("Year", "Author");
            await Ui.SettleAsync();
            Ui.Click(panel, "Move up");
            _manifest.Metadata.Select(x => x.Label).Should().Equal("Year", "Author");

            Ui.Click(panel, "Add: Value");
            await Ui.SettleAsync();
            GetFields(panel)[9].Text.Should().BeEmpty();
            GetFields(panel)[9].Text = "1901";
            _manifest.Metadata.First().Value.Select(x => x.Value).Should().Equal("1900", "1901");

            Ui.Click(panel, "Add: Metadata");
            await Ui.SettleAsync();
            GetFields(panel)[14].Text = "Place";
            _manifest.Metadata.Select(x => x.Label).Should().Equal("Year", "Author", "Place");

            Ui.Find<CheckBox>(panel).Single(x => x.IsChecked == true).IsChecked = false;
            _manifest.Behavior.Should().BeEmpty();
        });
    }

    [Fact]
    public Task Texts_Should_BeTranslated()
    {
        return RunAsync(async panel =>
        {
            await SelectAsync(_manifest);
            panel.Texts = new PropertyPanelTexts { Manifest = "Manifest (de)", Summary = "Zusammenfassung" };
            await Ui.SettleAsync();

            panel.Heading.Text.Should().Be("Manifest (de)");
            Ui.Find<TextBlock>(panel).Should().Contain(x => x.Text == "Zusammenfassung");
            GetFields(panel)[0].Text.Should().Be("Book");
        });
    }
}
