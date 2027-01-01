namespace IIIF.Manifests.Serializer.Viewer.Maui.Demo;

public sealed class App : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        return new Window(new NavigationPage(new MainPage())) { Title = "IIIF Viewer" };
    }
}
