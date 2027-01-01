using System.Windows;

namespace IIIF.Manifests.Serializer.Viewer.Wpf.Demo;

public partial class MainWindow
{
    public MainWindow()
    {
        InitializeComponent();
        Closed += (_, _) => ((MainViewModel)DataContext).Dispose();
    }

    private void OnEntrySelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is TableOfContentsEntry { Target: { } target }) Viewer.GoTo(target);
    }
}
