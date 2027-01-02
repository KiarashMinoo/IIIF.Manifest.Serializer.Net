namespace IIIF.Manifests.Serializer.Viewer.Maui.Demo;

/// <summary>
///     The viewer with its toolbar and an address.
/// </summary>
public sealed class MainPage : ContentPage
{
    public MainPage()
    {
        var model = new MainViewModel();
        BindingContext = model;
        this.SetBinding(TitleProperty, static (MainViewModel x) => x.Title);

        var viewer = new IiifManifestViewer { Connection = model.Connection, BackgroundColor = Color.FromArgb("#202020") };
        viewer.SetBinding(IiifManifestViewer.ManifestProperty, static (MainViewModel x) => x.Manifest);
        viewer.SetBinding(IiifManifestViewer.CurrentIndexProperty, static (MainViewModel x) => x.CurrentIndex);

        var url = new Entry { ReturnCommand = model.OpenCommand, Keyboard = Keyboard.Url, HorizontalOptions = LayoutOptions.Fill };
        url.SetBinding(Entry.TextProperty, static (MainViewModel x) => x.Url);
        var message = new Label();
        message.SetBinding(Label.TextProperty, static (MainViewModel x) => x.Message);

        var grid = new Grid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)] };
        grid.Add(url);
        grid.Add(message, 0, 1);
        grid.Add(new ViewerToolbar { Viewer = viewer }, 0, 2);
        Content = grid;
    }
}
