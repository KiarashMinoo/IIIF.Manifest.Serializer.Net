using Foundation;
using UIKit;

namespace IIIF.Manifests.Serializer.Viewer.Maui.Demo;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    private static void Main(string[] args)
    {
        UIApplication.Main(args, null, typeof(AppDelegate));
    }

    protected override MauiApp CreateMauiApp()
    {
        return MauiProgram.CreateMauiApp();
    }
}
