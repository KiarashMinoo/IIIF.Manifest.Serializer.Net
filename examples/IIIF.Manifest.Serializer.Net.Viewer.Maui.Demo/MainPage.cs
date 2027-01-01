namespace IIIF.Manifests.Serializer.Viewer.Maui.Demo;

/// <summary>
///     The viewer with an address and a few buttons.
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
        var page = new Label { VerticalOptions = LayoutOptions.Center };
        page.SetBinding(Label.TextProperty, static (MainViewModel x) => x.PageNumber);

        var buttons = new HorizontalStackLayout
        {
            Spacing = 8, HorizontalOptions = LayoutOptions.Center,
            Children =
            {
                new Button { Text = "‹", Command = viewer.PreviousCommand }, page, new Button { Text = "›", Command = viewer.NextCommand },
                new Button { Text = "−", Command = viewer.ZoomOutCommand }, new Button { Text = "+", Command = viewer.ZoomInCommand },
                new Button { Text = "Contents", Command = new Command(async () => await ShowContentsAsync(model, viewer)) }
            }
        };

        var grid = new Grid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)] };
        grid.Add(url);
        grid.Add(message, 0, 1);
        grid.Add(viewer, 0, 2);
        grid.Add(buttons, 0, 3);
        Content = grid;
    }

    private async Task ShowContentsAsync(MainViewModel model, IiifManifestViewer viewer)
    {
        var entries = model.Contents.SelectMany(Flatten).Where(x => x.Target is not null).ToList();
        var names = entries.Select((x, i) => $"{i + 1}. {x.Range.Label.FirstOrDefault()?.Value}").ToArray();
        var selected = Array.IndexOf(names, await DisplayActionSheetAsync("Contents", "Cancel", null, names));
        if (selected >= 0) viewer.GoTo(entries[selected].Target!);
    }

    private static IEnumerable<TableOfContentsEntry> Flatten(TableOfContentsEntry entry)
    {
        return entry.Children.SelectMany(Flatten).Prepend(entry);
    }
}
