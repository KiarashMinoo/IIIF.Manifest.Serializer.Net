using IIIF.Manifests.Serializer.Viewer.Maui;

namespace IIIF.Manifests.Serializer.Editor.Maui.Demo;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        return MauiApp.CreateBuilder().UseMauiApp<App>().UseIiifViewer().Build();
    }
}
