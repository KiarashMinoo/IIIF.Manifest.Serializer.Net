# Editor.Maui

## Contents

- [Overview](#overview)
- [Usage](#usage)
- [Layout](#layout)
- [Selection](#selection)
- [Toolbar](#toolbar)
- [Properties](#properties)
- [Checking](#checking)
- [Adding images](#adding-images)
- [Saving and exporting](#saving-and-exporting)
- [Limits](#limits)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [Tests](#tests)
- [Package Dependencies](#package-dependencies)
- [See Also](#see-also)

## Overview

`IIIF.Manifest.Serializer.Net.Editor.Maui` has .NET MAUI controls for a manifest editor. `ManifestEditor` shows the
images, the tree of the document, and the properties of the selected resource, all with one selection. `EditorToolbar` puts the
commands around it. They connect the [MAUI viewer](../../Viewer/Maui/README.md) to the view models of
[Editor.Core](../Core/README.md). Source: `editor/IIIF.Manifest.Serializer.Net.Editor.Maui`, namespace
`IIIF.Manifests.Serializer.Editor.Maui`.

[Editor](../README.md) has a complete first example, and
[Editor.Maui.Demo](../../../examples/IIIF.Manifest.Serializer.Net.Editor.Maui.Demo) is a small application that opens, edits, and saves files.

[↑ Back to top](#contents)

## Usage

Register the viewer in `MauiProgram`:

```csharp
builder.UseMauiApp<App>().UseIiifViewer();
```

```xml
<ContentPage xmlns:editor="clr-namespace:IIIF.Manifests.Serializer.Editor.Maui;assembly=IIIF.Manifest.Serializer.Net.Editor.Maui" ...>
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

`Document` is an [`EditorDocument`](../Core/README.md) of a manifest. Set its `Writer` to say where Save writes to:

```csharp
Document = new EditorDocument(manifest)
{
    Writer = (json, cancellationToken) => File.WriteAllTextAsync(path, json, cancellationToken)
};
```

For restricted images, set `ManifestEditor.Viewer.Connection`. The editor listens to its document, so set `Document` to null if
the document is used for longer than the editor. The editor never disposes it. It ignores documents of collections.

[↑ Back to top](#contents)

## Layout

| Width | `ManifestEditor` | `EditorToolbar` |
| --- | --- | --- |
| Below 600 | Tabs for the canvas, the structure, and the inspector | Floats at the bottom, with Save at the top end |
| 600 to 999 | Tree above the inspector, next to the canvas | Bar at the top |
| From 1000 | Tree, canvas, and inspector side by side | Bar at the top |

`Inspector` is a `PropertyPanel`, and takes any other view too. Set it to null, and its tab or column is only there while the
issues are shown. In narrow windows, the editor leaves space at the
bottom of the tree, the inspector, and the messages of the viewer, because the toolbar floats above them.

[↑ Back to top](#contents)

## Selection

`ManifestEditor.Selection` is the `SelectionModel` that everything shares.

- Tapping or clicking the canvas selects the topmost item there and shows it in the tree. Repeating it at the same place
  selects what lies below, ending with the canvas itself.
- Tapping beside the canvas clears the selection. As in the viewer, it turns the page if it is near the edge.
- Selecting or tapping a row of the tree goes to its canvas, and zooms to the part an annotation is on. In narrow windows this also opens the canvas tab.
- The viewer outlines what is selected.

Rows without a label show the last two parts of the id.

[↑ Back to top](#contents)

## Toolbar

`EditorToolbar` has a command property per button and hides the buttons that have no command. Disabled commands stay visible but pale. In
narrow windows, Check and Export are in the More menu. `Texts` translates the texts, and `AccentColor` colors Save, whose
text is black or white depending on the contrast.

[↑ Back to top](#contents)

## Properties

`PropertyPanel` has fields for everything a [`PropertyInspector`](../Core/README.md) offers: label, summary, metadata, required
statement, rights, and behaviors, with the issues of the resource above them. What is typed is in the document at once, and undone
in one step per field. `ManifestEditor.Properties` is the inspector. Bind a panel of your own to it:

```xml
<editor:ManifestEditor.Inspector>
    <local:MyPanel BindingContext="{Binding Properties, Source={x:Reference Editor}}" />
</editor:ManifestEditor.Inspector>
```

All texts have multi-line fields, because a field for one line would cut off the rest of a longer text on Windows.

[↑ Back to top](#contents)

## Checking

`ValidateCommand` lists the issues of the whole document in the place of the inspector, errors first. The list follows the
document while it is open. Tapping an issue selects its resource and opens its properties.

[↑ Back to top](#contents)

## Adding images

`AddImageCommand` asks for the photo library, a file, or the address of an IIIF image service. The new canvas goes after the
selected one, or to the end without a selection. It is labeled with the file name, or with the last part of the service's address.

A manifest refers to images by address, so a picked file has to be published somewhere. Set `ImageUploader` to do this:

```csharp
editor.ImageUploader = async (file, cancellationToken) => await storage.UploadAsync(file.Name, file.Data, cancellationToken);
```

Without it, the editor asks at which address the file will be published, and doesn't upload anything. In both cases, it shows the picked
file until the document is closed, through [`LocalImages`](../../Viewer/Maui/README.md#data-binding) of the viewer.

`ImageInfoProvider` fetches the `info.json` of image services. Set it if they need a sign-in.

JPEG, PNG, GIF, WebP, and TIFF files are accepted. HEIC files aren't, and most viewers on the web couldn't show them either. On iOS,
photos from the photo library are converted to JPEG (PNG files stay PNG) in full size, without their metadata.

The pickers need [platform setup](../README.md#net-maui), which MAUI describes in detail for the
[media picker](https://learn.microsoft.com/dotnet/maui/platform-integration/device-media/picker) and the
[file picker](https://learn.microsoft.com/dotnet/maui/platform-integration/storage/file-picker).

[↑ Back to top](#contents)

## Saving and exporting

Save runs `EditorDocument.SaveCommand`, and the editor shows a message if it fails. `ExportCommand` hands the document as
`manifest.json` to the share dialog of the system. Exporting doesn't count as saving.

[↑ Back to top](#contents)

## Limits

- Only Windows was tried on a device. The tests cover the rest without a platform.
- There are no buttons for removing or moving canvases. Run `EditCommands.Remove` and `EditCommands.Move` from your own.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `ManifestEditor` | control | Canvas, tree, and properties with one selection. | `Document`, `Properties`, `Inspector`, `Selection`, `Viewer`, `AddImageCommand`, `ValidateCommand`, `ExportCommand`, `ImageUploader`, `ImageInfoProvider`, `Texts` |
| `ManifestEditorTexts` | record | Names of the tabs, questions, and messages. | `Canvas`, `Structure`, `Inspector`, `Issues`, `AddImage`, `SaveFailed` |
| `PropertyPanel` | control | Fields for the selected resource. | `Inspector`, `Texts` |
| `PropertyPanelTexts` | record | Headings and button texts of the panel. | `Label`, `Summary`, `Metadata`, `Rights`, `Behaviors`, `Add`, `Remove` |
| `ImageFile` | record | A picked image. | `Name`, `Data` |
| `EditorToolbar` | control | Commands around a view. | `Body`, `UndoCommand`, `RedoCommand`, `AddImageCommand`, `ValidateCommand`, `ExportCommand`, `SaveCommand`, `AccentColor`, `Texts` |
| `EditorToolbarTexts` | record | Texts of the buttons. | `Undo`, `Redo`, `AddImage`, `Validate`, `Export`, `Save`, `More`, `Cancel` |

Internal: `TreeList` and `TreeRow` (a tree as an indented list, since MAUI has no tree view), `IssueList`,
`EditorDialogs` (pickers, questions, and sharing; tests replace it), `Theme`, and `IconButton` (its source is in Viewer.Maui).

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    EditorToolbar --> ManifestEditor
    ManifestEditor --> IiifManifestViewer
    ManifestEditor --> TreeList
    ManifestEditor --> PropertyPanel
    PropertyPanel <-->|PropertyInspector| EditorDocument
    EditorDocument -->|Refresh| IiifManifestViewer
    IiifManifestViewer -->|ContentTapped, HitTest| SelectionModel
    TreeList <-->|StructureTree| SelectionModel
    SelectionModel -->|Highlights| IiifManifestViewer
```

[↑ Back to top](#contents)

## Tests

`tests/IIIF.Manifest.Serializer.Net.Editor.Maui.Tests` runs on any system, without a device.

[↑ Back to top](#contents)

## Package Dependencies

`IIIF.Manifest.Serializer.Net.Viewer.Maui`, `IIIF.Manifest.Serializer.Net.Editor.Core`, and .NET MAUI (MIT).

[↑ Back to top](#contents)

## See Also

- [Editor.Core](../Core/README.md) for hit testing, the selection, and the trees
- [Viewer.Maui](../../Viewer/Maui/README.md) for the viewer and the platforms it runs on
- [Editor.Wpf](../Wpf/README.md) for the WPF controls
- [SDK_VERSIONING_GUIDE.md, Rounds 28 and 32](../../SDK_VERSIONING_GUIDE.md) for the design decisions
