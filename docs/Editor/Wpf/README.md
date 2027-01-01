# Editor.Wpf

## Contents

- [Overview](#overview)
- [Usage](#usage)
- [Layout](#layout)
- [Selection](#selection)
- [Toolbar](#toolbar)
- [Keyboard shortcuts](#keyboard-shortcuts)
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

`IIIF.Manifest.Serializer.Net.Editor.Wpf` has WPF controls for a manifest editor. `ManifestEditor` shows the tree of the
document, the images, and the properties of the selected resource side by side, all with one selection. `EditorToolbar` puts the
commands above it. They connect the [WPF viewer](../../Viewer/Wpf/README.md) to the view models of
[Editor.Core](../Core/README.md). Source: `editor/IIIF.Manifest.Serializer.Net.Editor.Wpf`, namespace
`IIIF.Manifests.Serializer.Editor.Wpf`.

[Editor](../README.md) has a complete first example, and
[Editor.Wpf.Demo](../../../examples/IIIF.Manifest.Serializer.Net.Editor.Wpf.Demo) is a small application that opens, edits, and saves files.

[↑ Back to top](#contents)

## Usage

The application has to target the same framework as for the [viewer](../../Viewer/Wpf/README.md#usage).

```xml
<Window xmlns:editor="clr-namespace:IIIF.Manifests.Serializer.Editor.Wpf;assembly=IIIF.Manifest.Serializer.Net.Editor.Wpf" ...>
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

The tree is on the left, the viewer in the middle, and the inspector on the right. In right-to-left windows, the sides are swapped. The user
can move the two splitters between them, and the columns grow and shrink with the window. They can't be detached, hidden, or rearranged.

`Inspector` is a `PropertyPanel`, and takes any other element too. Set it to null, and its column is only there while the issues are
shown. The column keeps the width that the user gave it.

[↑ Back to top](#contents)

## Selection

`ManifestEditor.Selection` is the `SelectionModel` that everything shares.

- Clicking the canvas selects the topmost item there and shows it in the tree. Clicking the same place again selects what lies
  below, ending with the canvas itself.
- Clicking beside the canvas clears the selection.
- Selecting or clicking a row of the tree goes to its canvas, and zooms to the part an annotation is on. Ranges
  are in the tree after the canvases. Their canvases can be opened, a range itself is only selected.
- The viewer outlines what is selected.

Rows without a label show the last two parts of the id.

[↑ Back to top](#contents)

## Toolbar

`EditorToolbar` has a command property per button and hides the buttons that have no command. Disabled commands stay visible but
pale. Buttons that don't fit move into the overflow menu of the bar; Save always stays. `Texts` translates the texts. `AccentBrush` and
`AccentForeground` color Save.

[↑ Back to top](#contents)

## Keyboard shortcuts

| Keys | Action |
| --- | --- |
| Ctrl+Z | Undo |
| Ctrl+Y | Redo |
| Ctrl+S | The `SaveCommand` of the toolbar, or without a toolbar, that of a document with a `Writer` |

They work wherever the focus is inside the editor or the toolbar. In text fields, they undo steps of the document instead of the
field's own changes. This also applies to text boxes in an inspector of your own. The editor handles the WPF commands
`ApplicationCommands.Undo`, `Redo`, and `Save`, so menu items can use these too:

```xml
<MenuItem Command="ApplicationCommands.Undo" CommandTarget="{Binding ElementName=Editor}" />
```

To save in your own way, bind your own command to `EditorToolbar.SaveCommand`, and Ctrl+S runs it. The toolbar handles Save for
whichever command it has, so a command binding on the window only gets Save if the toolbar has none.

The viewer has [keys of its own](../../Viewer/Wpf/README.md#input) for paging and zooming.

[↑ Back to top](#contents)

## Properties

`PropertyPanel` has fields for everything a [`PropertyInspector`](../Core/README.md) offers: label, summary, metadata, required
statement, rights, and behaviors, with the issues of the resource above them. What is typed is in the document at once, and undone
in one step per field. `ManifestEditor.Properties` is the inspector. Bind a panel of your own to it:

```xml
<editor:ManifestEditor.Inspector>
    <local:MyPanel DataContext="{Binding Properties, ElementName=Editor}" />
</editor:ManifestEditor.Inspector>
```

Enter starts a new line in summaries, metadata values, and the text of the required statement.

[↑ Back to top](#contents)

## Checking

`ValidateCommand` lists the issues of the whole document in the place of the inspector, errors first. The list follows the
document while it is open. Clicking an issue selects its resource and opens its properties.

[↑ Back to top](#contents)

## Adding images

`AddImageCommand` asks for a file or the address of an IIIF image service. The new canvas goes after the selected one, or to the end
without a selection. It is labeled with the file name, or with the last part of the service's address.

A manifest refers to images by address, so a picked file has to be published somewhere. Set `ImageUploader` to do this:

```csharp
editor.ImageUploader = async (file, cancellationToken) => await storage.UploadAsync(file.Name, file.Data, cancellationToken);
```

Without it, the editor asks at which address the file will be published, and doesn't upload anything. In both cases, it shows the picked
file until the document is closed, through [`LocalImages`](../../Viewer/Wpf/README.md#data-binding) of the viewer.

`ImageInfoProvider` fetches the `info.json` of image services. Set it if they need a sign-in.

The editor accepts JPEG, PNG, GIF, WebP, and TIFF files.

[↑ Back to top](#contents)

## Saving and exporting

Save runs `EditorDocument.SaveCommand`, and the editor shows a message if it fails. `ExportCommand` asks for a file name and writes the
document there as JSON. Exporting doesn't count as saving.

[↑ Back to top](#contents)

## Limits

- There are no buttons for removing or moving canvases. Run `EditCommands.Remove` and `EditCommands.Move` from your own.
- The panels can't float or be docked elsewhere.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `ManifestEditor` | control | Tree, canvas, and properties with one selection. | `Document`, `Properties`, `Inspector`, `Selection`, `Viewer`, `AddImageCommand`, `ValidateCommand`, `ExportCommand`, `ImageUploader`, `ImageInfoProvider`, `Texts` |
| `ManifestEditorTexts` | record | Questions and messages. | `Issues`, `AddImage`, `FromFile`, `FromService`, `Export`, `SaveFailed` |
| `PropertyPanel` | control | Fields for the selected resource. | `Inspector`, `Texts` |
| `PropertyPanelTexts` | record | Headings and button texts of the panel. | `Label`, `Summary`, `Metadata`, `Rights`, `Behaviors`, `Add`, `Remove` |
| `ImageFile` | record | A picked image. | `Name`, `Data` |
| `EditorToolbar` | control | Commands above its content. | `UndoCommand`, `RedoCommand`, `AddImageCommand`, `ValidateCommand`, `ExportCommand`, `SaveCommand`, `AccentBrush`, `AccentForeground`, `Texts` |
| `EditorToolbarTexts` | record | Texts of the buttons. | `Undo`, `Redo`, `AddImage`, `Validate`, `Export`, `Save` |

Internal: `TreeList` (a `TreeView` that only creates the rows on screen), `IssueList`, `FieldList`, `Shortcuts`, `EditorDialogs` (file
dialogs, questions, and messages; tests replace it), and two converters. `ResourceText` is in `editor/Shared`, which the
[MAUI editor](../Maui/README.md) compiles as well.

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    EditorToolbar --> ManifestEditor
    Shortcuts -->|Ctrl+Z, Ctrl+Y, Ctrl+S| EditorDocument
    ManifestEditor --> IiifManifestViewer
    ManifestEditor --> TreeList
    ManifestEditor --> PropertyPanel
    PropertyPanel <-->|PropertyInspector| EditorDocument
    EditorDocument -->|Refresh| IiifManifestViewer
    IiifManifestViewer -->|ContentClicked, HitTest| SelectionModel
    TreeList <-->|StructureTree| SelectionModel
    SelectionModel -->|Highlights| IiifManifestViewer
```

[↑ Back to top](#contents)

## Tests

`tests/IIIF.Manifest.Serializer.Net.Editor.Wpf.Tests` runs on Windows only and opens real windows. The workflows run on Linux, where they
build this project but can't run it, so run it locally after changing the controls:

```powershell
dotnet test tests/IIIF.Manifest.Serializer.Net.Editor.Wpf.Tests
```

[↑ Back to top](#contents)

## Package Dependencies

`IIIF.Manifest.Serializer.Net.Viewer.Wpf` and `IIIF.Manifest.Serializer.Net.Editor.Core`.

[↑ Back to top](#contents)

## See Also

- [Editor.Core](../Core/README.md) for hit testing, the selection, undo and redo, and the trees
- [Viewer.Wpf](../../Viewer/Wpf/README.md) for the viewer in the middle
- [Editor.Maui](../Maui/README.md) for the .NET MAUI controls
- [SDK_VERSIONING_GUIDE.md, Round 33](../../SDK_VERSIONING_GUIDE.md) for the design decisions
