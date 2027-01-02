namespace IIIF.Manifests.Serializer.Viewer.Wpf.Demo;

public partial class MainWindow
{
    public MainWindow()
    {
        InitializeComponent();
        Closed += (_, _) => ((MainViewModel)DataContext).Dispose();
    }
}
