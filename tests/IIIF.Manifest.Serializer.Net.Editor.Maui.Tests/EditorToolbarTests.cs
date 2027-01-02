using System;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Viewer.Maui.Tests;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Graphics;
using Xunit;

namespace IIIF.Manifests.Serializer.Editor.Maui.Tests;

public class EditorToolbarTests
{
    private static EditorToolbar Create(Action<string>? execute = null)
    {
        return new EditorToolbar
        {
            UndoCommand = CreateCommand("undo"), RedoCommand = CreateCommand("redo"), AddImageCommand = CreateCommand("add"),
            ValidateCommand = CreateCommand("validate"), ExportCommand = CreateCommand("export"), SaveCommand = CreateCommand("save")
        };

        Command CreateCommand(string name)
        {
            return new Command(() => execute?.Invoke(name));
        }
    }

    private static void Resize(EditorToolbar toolbar, double width)
    {
        ((IView)toolbar).Measure(width, 800);
        ((IView)toolbar).Arrange(new Rect(0, 0, width, 800));
    }

    private static IconButton[] GetVisible(EditorToolbar toolbar)
    {
        return new[] { toolbar.Undo, toolbar.Redo, toolbar.AddImage, toolbar.Validate, toolbar.Export, toolbar.More }.Where(x => x.IsVisible).ToArray();
    }

    [Theory]
    [InlineData(400, false)]
    [InlineData(599, false)]
    [InlineData(600, true)]
    [InlineData(1200, true)]
    public Task Layout_Should_FloatInNarrowWindows_AndBeABarInWideOnes(double width, bool isWide)
    {
        return UiThread.RunAsync(() =>
        {
            var toolbar = Create();
            Resize(toolbar, isWide ? 400 : 1200);
            Resize(toolbar, width);

            GetVisible(toolbar).Should().Equal(isWide
                ? [toolbar.Undo, toolbar.Redo, toolbar.AddImage, toolbar.Validate, toolbar.Export]
                : [toolbar.Undo, toolbar.Redo, toolbar.AddImage, toolbar.More]);
            Grid.GetRow(toolbar.Bar).Should().Be(isWide ? 0 : 1);
            Grid.GetRow(toolbar.Save).Should().Be(isWide ? 0 : 1);
            toolbar.Bar.VerticalOptions.Should().Be(isWide ? LayoutOptions.Fill : LayoutOptions.End);
            toolbar.Save.IsVisible.Should().BeTrue();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Commands_Should_HideAndDisableTheirButtons()
    {
        return UiThread.RunAsync(() =>
        {
            var toolbar = new EditorToolbar();
            toolbar.Bar.IsVisible.Should().BeFalse();
            toolbar.Save.IsVisible.Should().BeFalse();

            var canUndo = false;
            var undo = new Command(() => { }, () => canUndo);
            toolbar.UndoCommand = undo;
            GetVisible(toolbar).Should().Equal(toolbar.Undo);
            toolbar.Undo.Button.IsEnabled.Should().BeFalse();
            toolbar.Undo.IconOpacity.Should().BeLessThan(1);

            canUndo = true;
            undo.ChangeCanExecute();
            toolbar.Undo.Button.IsEnabled.Should().BeTrue();
            toolbar.Undo.IconOpacity.Should().Be(1);

            var canSave = false;
            var save = new Command(() => { }, () => canSave);
            toolbar.SaveCommand = save;
            toolbar.Save.IsEnabled.Should().BeFalse();
            toolbar.Save.Opacity.Should().BeLessThan(1);

            canSave = true;
            save.ChangeCanExecute();
            toolbar.Save.IsEnabled.Should().BeTrue();
            toolbar.Save.Opacity.Should().Be(1);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Menu_Should_RunTheSelectedCommand_AndOfferOnlyWhatIsPossible()
    {
        return UiThread.RunAsync(() =>
        {
            string? executed = null;
            string[] offered = [];
            var answer = "Export";
            var toolbar = Create(x => executed = x);
            toolbar.MenuPresenter = (_, _, entries) =>
            {
                offered = entries;
                return Task.FromResult<string?>(answer);
            };

            toolbar.More.Button.Command.Execute(null);
            offered.Should().Equal("Check", "Export");
            executed.Should().Be("export");

            executed = null;
            answer = "Cancel";
            toolbar.ValidateCommand = new Command(() => { }, () => false);
            toolbar.More.Button.Command.Execute(null);
            offered.Should().Equal("Export");
            executed.Should().BeNull();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Texts_Should_ReachTooltipsAndScreenReaders()
    {
        return UiThread.RunAsync(() =>
        {
            var toolbar = Create();
            toolbar.Texts = new EditorToolbarTexts { Undo = "Zurück", Save = "Sichern" };

            SemanticProperties.GetDescription(toolbar.Undo.Button).Should().Be("Zurück");
            ToolTipProperties.GetText(toolbar.Undo.Button).Should().Be("Zurück");
            toolbar.Save.Text.Should().Be("Sichern");

            toolbar.AccentColor = Colors.Yellow;
            toolbar.Save.TextColor.Should().Be(Colors.Black);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Body_Should_LieBelowTheButtons_AndBeReplaceable()
    {
        return UiThread.RunAsync(() =>
        {
            var toolbar = Create();
            toolbar.Body = new BoxView();
            var body = new BoxView();
            toolbar.Body = body;

            var layout = (Grid)toolbar.Content;
            layout.Children.Should().HaveCount(3);
            layout.Children[0].Should().BeSameAs(body);
            Grid.GetRow(body).Should().Be(1);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Xaml_Should_Work()
    {
        return UiThread.RunAsync(() =>
        {
            var page = new ContentPage().LoadFromXaml("""
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:iiif="clr-namespace:IIIF.Manifests.Serializer.Editor.Maui;assembly=IIIF.Manifest.Serializer.Net.Editor.Maui">
                    <iiif:EditorToolbar UndoCommand="{Binding Undo}" SaveCommand="{Binding Save}" AccentColor="DarkGreen">
                        <Label Text="body" />
                    </iiif:EditorToolbar>
                </ContentPage>
                """);
            page.BindingContext = new { Undo = new Command(() => { }), Save = new Command(() => { }) };

            var toolbar = (EditorToolbar)page.Content;
            toolbar.Body.Should().BeOfType<Label>();
            GetVisible(toolbar).Should().Equal(toolbar.Undo);
            toolbar.Save.IsVisible.Should().BeTrue();
            return Task.CompletedTask;
        });
    }
}
