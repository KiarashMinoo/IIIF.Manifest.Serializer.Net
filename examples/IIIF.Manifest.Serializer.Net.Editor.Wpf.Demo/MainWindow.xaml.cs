using System.Windows;
using IIIF.Manifests.Serializer.Nodes;

namespace IIIF.Manifests.Serializer.Editor.Wpf.Demo;

public partial class MainWindow
{
    public MainWindow()
    {
        InitializeComponent();
        var model = (MainViewModel)DataContext;
        Editor.Viewer.Connection = model.Connection;
        Closing += (_, e) => e.Cancel = !model.CanDiscardChanges();
        Closed += (_, _) => model.Dispose();
    }

    // Changes that the editor has no button for also go through the history, so that they can be undone.
    private void OnRemoveCanvas(object sender, RoutedEventArgs e)
    {
        if (Editor.Document is { Resource: Manifest manifest } document && Editor.Selection.Current is Canvas canvas)
            document.History.Execute(EditCommands.Remove(manifest, canvas));
    }
}
