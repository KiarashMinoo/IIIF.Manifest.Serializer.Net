using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Viewer.Skia;

namespace IIIF.Manifests.Serializer.Editor.Maui.Demo;

/// <summary>
///     The editor with its toolbar, and the application's own commands in the title bar.
/// </summary>
public sealed class MainPage : ContentPage
{
    public MainPage()
    {
        var model = new MainViewModel
        {
            AskAsync = (title, text) => DisplayPromptAsync(title, null, initialValue: text),
            ConfirmAsync = question => DisplayAlertAsync("IIIF Editor", question, "Yes", "No"),
            ChooseAsync = async (title, entries) => await DisplayActionSheetAsync(title, "Cancel", null, entries) is { } entry && entries.Contains(entry) ? entry : null
        };
        BindingContext = model;
        this.SetBinding(TitleProperty, static (MainViewModel x) => x.Title);

        var editor = new ManifestEditor();
        editor.Viewer.Connection = model.Connection;
        editor.SetBinding(ManifestEditor.DocumentProperty, static (MainViewModel x) => x.Document);

        // Plug-ins: one shows the annotations of the document, and one lets the user draw new ones.
        var annotations = new AnnotationOverlay();
        var drawing = new AnnotationDrawing(() => editor.Document, _ => DisplayPromptAsync("Annotation", "Text")) { Tolerance = 24 }; // for fingers
        drawing.Changed += (_, _) => Repaint(editor, drawing);
        editor.Viewer.Overlays.Add(annotations);
        editor.Viewer.Overlays.Add(drawing);
        editor.Selection.Changed += (_, _) =>
        {
            annotations.Selected = editor.Selection.Current as Annotation;
            model.Message = annotations.Selected?.GetText() ?? string.Empty;
            Repaint(editor, annotations);
        };
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Document)) drawing.Tool = AnnotationTool.None;
        };

        var toolbar = new EditorToolbar
        {
            Body = editor, AddImageCommand = editor.AddImageCommand, ValidateCommand = editor.ValidateCommand, ExportCommand = editor.ExportCommand,
            // A command of the application, because it asks for a file name if there is none yet.
            SaveCommand = model.SaveCommand
        };
        toolbar.SetBinding(EditorToolbar.UndoCommandProperty, static (MainViewModel x) => x.Document?.History.UndoCommand);
        toolbar.SetBinding(EditorToolbar.RedoCommandProperty, static (MainViewModel x) => x.Document?.History.RedoCommand);

        var message = new Label { Margin = new Thickness(8, 4) };
        message.SetBinding(Label.TextProperty, static (MainViewModel x) => x.Message);

        ToolbarItems.Add(new ToolbarItem { Text = "Open address", Command = model.OpenAddressCommand });
        ToolbarItems.Add(new ToolbarItem { Text = "Open file", Command = model.OpenFileCommand, Order = ToolbarItemOrder.Secondary });
        ToolbarItems.Add(new ToolbarItem { Text = "Open saved", Command = model.OpenSavedCommand, Order = ToolbarItemOrder.Secondary });
        ToolbarItems.Add(new ToolbarItem { Text = "Remove canvas", Command = new Command(() => RemoveCanvas(editor)), Order = ToolbarItemOrder.Secondary });

        AddTool("Draw rectangle", AnnotationTool.Rectangle, "Drag to draw.");
        AddTool("Draw polygon", AnnotationTool.Polygon, "Tap the corners, and the first one again to finish.");
        ToolbarItems.Add(new ToolbarItem { Text = "Finish polygon", Command = new Command(drawing.Finish), Order = ToolbarItemOrder.Secondary });
        ToolbarItems.Add(new ToolbarItem { Text = "Stop drawing", Command = new Command(() => drawing.Tool = AnnotationTool.None), Order = ToolbarItemOrder.Secondary });

        var grid = new Grid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)] };
        grid.Add(message);
        grid.Add(toolbar, 0, 1);
        Content = grid;

        void AddTool(string text, AnnotationTool tool, string help)
        {
            ToolbarItems.Add(new ToolbarItem { Text = text, Command = new Command(async () => await StartAsync()), Order = ToolbarItemOrder.Secondary });

            async Task StartAsync()
            {
                if (!await model.UseVersionWithAnnotationsAsync()) return;

                drawing.Tool = tool;
                model.Message = help;
            }
        }
    }

    private static void Repaint(ManifestEditor editor, IViewerOverlay overlay)
    {
        var overlays = editor.Viewer.Overlays;
        overlays[overlays.IndexOf(overlay)] = overlay;
    }

    // Changes that the editor has no button for also go through the history, so that they can be undone.
    private static void RemoveCanvas(ManifestEditor editor)
    {
        if (editor.Document is { Resource: Manifest manifest } document && editor.Selection.Current is Nodes.Canvas canvas)
            document.History.Execute(EditCommands.Remove(manifest, canvas));
    }
}
