# Editor

Three NuGet packages for editing IIIF manifests in .NET applications. An application only installs one of them: Editor.Wpf and
Editor.Maui bring Editor.Core and the matching [viewer](../Viewer/README.md) along.

| Package | Use it for | Docs |
| --- | --- | --- |
| `IIIF.Manifest.Serializer.Net.Editor.Core` | An editor with your own controls: hit testing, selection, trees, undo and redo, a property inspector, and saving. No UI dependency. | [Editor.Core](./Core/README.md) |
| `IIIF.Manifest.Serializer.Net.Editor.Wpf` | Finished controls for WPF. | [Editor.Wpf](./Wpf/README.md) |
| `IIIF.Manifest.Serializer.Net.Editor.Maui` | Finished controls for .NET MAUI on Android, iOS, macOS, and Windows. | [Editor.Maui](./Maui/README.md) |

## Contents

- [View model](#view-model)
- [WPF](#wpf)
- [.NET MAUI](#net-maui)
- [Data binding](#data-binding)
- [Undo and redo](#undo-and-redo)
- [Saving](#saving)
- [Sample applications](#sample-applications)
- [See Also](#see-also)

## View model

Both platforms have a `ManifestEditor` and an `EditorToolbar`, and bind to the same view model. The application opens the
file and says where to write it. An `EditorDocument` does the rest:

```csharp
using System.ComponentModel;
using System.IO;
using IIIF.Manifests.Serializer;
using IIIF.Manifests.Serializer.Editor;

public sealed class EditorViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public EditorDocument? Document { get; private set; }

    public async Task OpenAsync(string path)
    {
        var json = await File.ReadAllTextAsync(path);
        var version = IiifPresentationVersionDetector.Detect(json);
        if (version is not (IiifPresentationVersion.V2_0 or IiifPresentationVersion.V2_1)) version = IiifPresentationVersion.V3_0;

        var old = Document;
        Document = new EditorDocument(IiifSerializer.DeserializeManifest(json), version)
        {
            Writer = (text, cancellationToken) => File.WriteAllTextAsync(path, text, cancellationToken)
        };
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Document)));
        old?.Dispose(); // after the editor has let go of it
    }
}
```

Passing the detected version keeps a 2.x file in its version. Without it, the document is saved as 3.0.

[↑ Back to top](#contents)

## WPF

```powershell
dotnet add package IIIF.Manifest.Serializer.Net.Editor.Wpf
```

The project has to target `net10.0-windows10.0.19041.0` or later.

```xml
<Window x:Class="MyApp.MainWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:editor="clr-namespace:IIIF.Manifests.Serializer.Editor.Wpf;assembly=IIIF.Manifest.Serializer.Net.Editor.Wpf">
    <editor:EditorToolbar UndoCommand="{Binding Document.History.UndoCommand}"
                          RedoCommand="{Binding Document.History.RedoCommand}"
                          SaveCommand="{Binding Document.SaveCommand}"
                          AddImageCommand="{Binding AddImageCommand, ElementName=Editor}"
                          ValidateCommand="{Binding ValidateCommand, ElementName=Editor}"
                          ExportCommand="{Binding ExportCommand, ElementName=Editor}">
        <editor:ManifestEditor x:Name="Editor" Document="{Binding Document}" />
    </editor:EditorToolbar>
</Window>
```

```csharp
public partial class MainWindow
{
    public MainWindow()
    {
        InitializeComponent();
        var model = new EditorViewModel();
        DataContext = model;
        Loaded += async (_, _) => await model.OpenAsync(@"C:\Books\manifest.json");
    }
}
```

[Editor.Wpf](./Wpf/README.md) lists the keyboard shortcuts, and how to upload images or replace the property panel.

[↑ Back to top](#contents)

## .NET MAUI

```powershell
dotnet add package IIIF.Manifest.Serializer.Net.Editor.Maui
```

Register the viewer in `MauiProgram`:

```csharp
using IIIF.Manifests.Serializer.Viewer.Maui;

builder.UseMauiApp<App>().UseIiifViewer();
```

```xml
<ContentPage x:Class="MyApp.MainPage"
             xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:editor="clr-namespace:IIIF.Manifests.Serializer.Editor.Maui;assembly=IIIF.Manifest.Serializer.Net.Editor.Maui">
    <editor:EditorToolbar UndoCommand="{Binding Document.History.UndoCommand}"
                          RedoCommand="{Binding Document.History.RedoCommand}"
                          SaveCommand="{Binding Document.SaveCommand}"
                          AddImageCommand="{Binding AddImageCommand, Source={x:Reference Editor}}"
                          ValidateCommand="{Binding ValidateCommand, Source={x:Reference Editor}}"
                          ExportCommand="{Binding ExportCommand, Source={x:Reference Editor}}">
        <editor:ManifestEditor x:Name="Editor" Document="{Binding Document}" />
    </editor:EditorToolbar>
</ContentPage>
```

```csharp
public partial class MainPage
{
    private readonly EditorViewModel _model = new();

    public MainPage()
    {
        InitializeComponent();
        BindingContext = _model;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var path = Path.Combine(FileSystem.AppDataDirectory, "manifest.json");
        if (_model.Document is null && File.Exists(path)) await _model.OpenAsync(path);
    }
}
```

Loading images and picking files needs some setup in the application:

| Platform | Setup |
| --- | --- |
| Android | The permissions `INTERNET`, `READ_MEDIA_IMAGES`, and, up to Android 12, `READ_EXTERNAL_STORAGE` |
| iOS | `NSPhotoLibraryUsageDescription` in `Info.plist`, and the iCloud capability for the file picker |
| macOS | `NSPhotoLibraryUsageDescription` in `Info.plist`, and entitlements for files and pictures in a sandboxed application |
| Windows | None |

A file from a picker is often a copy. Writing to its path then doesn't change the original, so keep documents in the folder of the
application and let users send them elsewhere with Export.

[Editor.Maui](./Maui/README.md) describes the layouts for phones and wide windows.

[↑ Back to top](#contents)

## Data binding

| Bind | To |
| --- | --- |
| `ManifestEditor.Document` | An `EditorDocument` of the application. Set it to null or to another document at any time. |
| Undo and Redo of the toolbar | `UndoCommand` and `RedoCommand` of `Document.History` |
| Save of the toolbar | `Document.SaveCommand`, or a command of the application, e.g. to ask for a file name first |
| Add image, Check, and Export | The commands of the `ManifestEditor` |
| A title such as `*book.json` | `Document.HasChanges` |
| A panel of your own | `ManifestEditor.Properties`, a [`PropertyInspector`](./Core/README.md#property-inspector) |

The toolbar hides the buttons that have no command.

[↑ Back to top](#contents)

## Undo and redo

Every change is a command that `Document.History` runs and remembers. The controls do this by themselves. A change of the
application has to go through the history too, or the user can't undo it:

```csharp
if (editor.Document is { Resource: Manifest manifest } document && editor.Selection.Current is Canvas canvas)
    document.History.Execute(EditCommands.Remove(manifest, canvas));
```

`EditCommands.Group` makes one step of several commands, and `IEditCommand` is for changes that `EditCommands` has no method for.

To let the user draw annotations on a page, add the plug-in [Annotations.Editor](../Extensions/Annotations.Editor/README.md).
[Editor.Core](./Core/README.md#undo-and-redo) lists all commands and rules.

[↑ Back to top](#contents)

## Saving

The document counts as saved as soon as `Writer` returns. Two consequences:

- Ask for a file name before saving, not in `Writer`. If the user cancels the question there, the document looks saved although it isn't.
- Let exceptions out of `Writer`. The document then stays changed, and the editor shows a message.

Export writes a copy and leaves `HasChanges` as it is. What the library can't read is missing from the saved file; see
[Editor.Core](./Core/README.md#saving-and-validation).

[↑ Back to top](#contents)

## Sample applications

Both samples open a manifest by address or from a file, save it, draw annotations on it, and have a button of their own that removes a canvas. Their view
models also ask for a file name, warn before changes are lost, and replace the file only after all of it was written.

| Sample | Needs | Command |
| --- | --- | --- |
| [Editor.Wpf.Demo](../../examples/IIIF.Manifest.Serializer.Net.Editor.Wpf.Demo) | Windows | `dotnet run --project examples/IIIF.Manifest.Serializer.Net.Editor.Wpf.Demo` |
| [Editor.Maui.Demo](../../examples/IIIF.Manifest.Serializer.Net.Editor.Maui.Demo) | `dotnet workload install maui` | `dotnet run --project examples/IIIF.Manifest.Serializer.Net.Editor.Maui.Demo -f net10.0-windows10.0.19041.0` |

[↑ Back to top](#contents)

## See Also

- [Viewer](../Viewer/README.md) for applications that only show manifests
- [`../README.md`](../README.md) for reading, writing, and validating manifests
- [`../SDK_VERSIONING_GUIDE.md`](../SDK_VERSIONING_GUIDE.md), Rounds 27 to 34, for the design decisions
