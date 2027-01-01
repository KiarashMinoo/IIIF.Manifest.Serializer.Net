namespace IIIF.Manifests.Serializer.Viewer.Maui.Demo;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        return MauiApp.CreateBuilder().UseMauiApp<App>().UseIiifViewer().Build();
    }
}
