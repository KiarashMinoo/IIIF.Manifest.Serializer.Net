# Viewer

Four NuGet packages that show IIIF manifests in .NET applications. An application only installs one of them: Viewer.Wpf and
Viewer.Maui depend on Viewer.Skia, which depends on Viewer.Core.

| Package | Use it for | Docs |
| --- | --- | --- |
| `IIIF.Manifest.Serializer.Net.Viewer.Core` | A viewer with your own drawing code: zoom levels, tile URLs, paging, table of contents, and sign-in. No UI dependency. | [Viewer.Core](./Core/README.md) |
| `IIIF.Manifest.Serializer.Net.Viewer.Skia` | A control for another UI framework that SkiaSharp supports: pan, zoom, tile loading, and a tile cache. | [Viewer.Skia](./Skia/README.md) |
| `IIIF.Manifest.Serializer.Net.Viewer.Wpf` | A finished control for WPF. | [Viewer.Wpf](./Wpf/README.md) |
| `IIIF.Manifest.Serializer.Net.Viewer.Maui` | A finished control for .NET MAUI on Android, iOS, macOS, and Windows. | [Viewer.Maui](./Maui/README.md) |

## Contents

- [View model](#view-model)
- [WPF](#wpf)
- [.NET MAUI](#net-maui)
- [Sample applications](#sample-applications)
- [See Also](#see-also)

## View model

Both controls are called `IiifManifestViewer` and bind to the same view model. The application loads the manifest, and the
control writes the page that the user turns to into `CurrentIndex`:

```csharp
using System.ComponentModel;
using System.Net.Http;
using IIIF.Manifests.Serializer;
using IIIF.Manifests.Serializer.Nodes;

public sealed class BookViewModel : INotifyPropertyChanged
{
    private static readonly HttpClient Client = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public Manifest? Manifest { get; private set; }

    public int CurrentIndex
    {
        get;
        set
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentIndex)));
        }
    }

    public async Task OpenAsync(string url)
    {
        Manifest = IiifSerializer.DeserializeManifest(await Client.GetStringAsync(url));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Manifest)));
    }
}
```

`DeserializeManifest` reads Presentation API 2.0, 2.1, and 3.0, and the controls show all of them.

[↑ Back to top](#contents)

## WPF

```powershell
dotnet add package IIIF.Manifest.Serializer.Net.Viewer.Wpf
```

The project has to target `net10.0-windows10.0.19041.0` or later.

```xml
<Window x:Class="MyApp.MainWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:iiif="clr-namespace:IIIF.Manifests.Serializer.Viewer.Wpf;assembly=IIIF.Manifest.Serializer.Net.Viewer.Wpf">
    <DockPanel>
        <Button DockPanel.Dock="Bottom" Content="Next" Command="NavigationCommands.NextPage"
                CommandTarget="{Binding ElementName=Viewer}" />
        <iiif:IiifManifestViewer x:Name="Viewer" Background="#202020"
                                 Manifest="{Binding Manifest}" CurrentIndex="{Binding CurrentIndex}" />
    </DockPanel>
</Window>
```

```csharp
public partial class MainWindow
{
    public MainWindow()
    {
        InitializeComponent();
        var model = new BookViewModel();
        DataContext = model;
        Loaded += async (_, _) => await model.OpenAsync("https://iiif.io/api/cookbook/recipe/0009-book-1/manifest.json");
    }
}
```

[Viewer.Wpf](./Wpf/README.md) lists the mouse and keyboard input, the binding rules, and how to let users sign in.

[↑ Back to top](#contents)

## .NET MAUI

```powershell
dotnet add package IIIF.Manifest.Serializer.Net.Viewer.Maui
```

Register the control in `MauiProgram`. On Android, the application also needs the `INTERNET` permission.

```csharp
using IIIF.Manifests.Serializer.Viewer.Maui;

builder.UseMauiApp<App>().UseIiifViewer();
```

```xml
<ContentPage x:Class="MyApp.MainPage"
             xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:iiif="clr-namespace:IIIF.Manifests.Serializer.Viewer.Maui;assembly=IIIF.Manifest.Serializer.Net.Viewer.Maui">
    <Grid RowDefinitions="*,Auto">
        <iiif:IiifManifestViewer x:Name="Viewer" BackgroundColor="#202020"
                                 Manifest="{Binding Manifest}" CurrentIndex="{Binding CurrentIndex}" />
        <Button Grid.Row="1" Text="Next" Command="{Binding NextCommand, Source={x:Reference Viewer}}" />
    </Grid>
</ContentPage>
```

```csharp
public partial class MainPage
{
    private readonly BookViewModel _model = new();

    public MainPage()
    {
        InitializeComponent();
        BindingContext = _model;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_model.Manifest is null) await _model.OpenAsync("https://iiif.io/api/cookbook/recipe/0009-book-1/manifest.json");
    }
}
```

[Viewer.Maui](./Maui/README.md) lists the supported platform versions, the touch input, the binding rules, and how to let users
sign in.

[↑ Back to top](#contents)

## Sample applications

Both samples open any manifest by its address, page through it, show its table of contents, and support sign-in. Their view
models also show how to report errors.

| Sample | Needs | Command |
| --- | --- | --- |
| [Viewer.Wpf.Demo](../../examples/IIIF.Manifest.Serializer.Net.Viewer.Wpf.Demo) | Windows | `dotnet run --project examples/IIIF.Manifest.Serializer.Net.Viewer.Wpf.Demo` |
| [Viewer.Maui.Demo](../../examples/IIIF.Manifest.Serializer.Net.Viewer.Maui.Demo) | `dotnet workload install maui` | `dotnet run --project examples/IIIF.Manifest.Serializer.Net.Viewer.Maui.Demo -f net10.0-windows10.0.19041.0` |

[↑ Back to top](#contents)

## See Also

- [`../README.md`](../README.md) for reading, writing, and validating manifests
- [`../SDK_VERSIONING_GUIDE.md`](../SDK_VERSIONING_GUIDE.md), Rounds 20 to 26, for the design decisions
