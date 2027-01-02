using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Viewer.Skia;

namespace IIIF.Manifests.Serializer.Editor.Wpf.Demo;

public partial class MainWindow
{
    private readonly AnnotationOverlay _annotations = new();
    private readonly AnnotationDrawing _drawing;

    public MainWindow()
    {
        InitializeComponent();
        var model = (MainViewModel)DataContext;
        Editor.Viewer.Connection = model.Connection;

        // Plug-ins: one shows the annotations of the document, and one lets the user draw new ones.
        _drawing = new AnnotationDrawing(() => Editor.Document, _ => Task.FromResult(new TextDialog(this, "Text of the annotation").Ask()));
        _drawing.Changed += (_, _) => Repaint(_drawing);
        Editor.Viewer.Overlays.Add(_annotations);
        Editor.Viewer.Overlays.Add(_drawing);
        Editor.Selection.Changed += (_, _) => ShowSelectedAnnotation(model);
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Document)) SetTool(AnnotationTool.None);
        };
        PreviewKeyDown += OnPreviewKeyDown;

        Closing += (_, e) => e.Cancel = !model.CanDiscardChanges();
        Closed += (_, _) => model.Dispose();
    }

    // Changes that the editor has no button for also go through the history, so that they can be undone.
    private void OnRemoveCanvas(object sender, RoutedEventArgs e)
    {
        if (Editor.Document is { Resource: Manifest manifest } document && Editor.Selection.Current is Canvas canvas)
            document.History.Execute(EditCommands.Remove(manifest, canvas));
    }

    private void OnToolClick(object sender, RoutedEventArgs e)
    {
        var tool = sender == Polygon ? AnnotationTool.Polygon : AnnotationTool.Rectangle;
        var isOn = ((ToggleButton)sender).IsChecked == true && ((MainViewModel)DataContext).UseVersionWithAnnotations();
        SetTool(isOn ? tool : AnnotationTool.None);
    }

    private void SetTool(AnnotationTool tool)
    {
        _drawing.Tool = tool;
        Rectangle.IsChecked = tool == AnnotationTool.Rectangle;
        Polygon.IsChecked = tool == AnnotationTool.Polygon;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_drawing.Tool == AnnotationTool.None || Keyboard.FocusedElement is TextBoxBase) return;

        switch (e.Key)
        {
            case Key.Enter when _drawing.CanFinish:
                _drawing.Finish();
                break;
            case Key.Back when _drawing.RemoveLastCorner():
                break;
            case Key.Escape:
                _drawing.Cancel();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void ShowSelectedAnnotation(MainViewModel model)
    {
        _annotations.Selected = Editor.Selection.Current as Annotation;
        model.Message = _annotations.Selected?.GetText() ?? string.Empty;
        Repaint(_annotations);
    }

    private void Repaint(IViewerOverlay overlay)
    {
        var overlays = Editor.Viewer.Overlays;
        overlays[overlays.IndexOf(overlay)] = overlay;
    }
}
