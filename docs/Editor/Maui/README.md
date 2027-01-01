# Editor.Maui

## Contents

- [Overview](#overview)
- [Usage](#usage)
- [Layout](#layout)
- [Selection](#selection)
- [Toolbar](#toolbar)
- [What is missing](#what-is-missing)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [Tests](#tests)
- [Package Dependencies](#package-dependencies)
- [See Also](#see-also)

## Overview

`IIIF.Manifest.Serializer.Net.Editor.Maui` has two .NET MAUI controls for a manifest editor. `ManifestEditor` shows the
images, the tree of the document, and a view of yours for properties, all with one selection. `EditorToolbar` puts the
commands around it. They connect the [MAUI viewer](../../Viewer/Maui/README.md) to the view models of
[Editor.Core](../Core/README.md). Source: `editor/IIIF.Manifest.Serializer.Net.Editor.Maui`, namespace
`IIIF.Manifests.Serializer.Editor.Maui`.

The package isn't published yet.

[↑ Back to top](#contents)

## Usage

Register the viewer in `MauiProgram`:

```csharp
builder.UseMauiApp<App>().UseIiifViewer();
```

```xml
<ContentPage xmlns:editor="clr-namespace:IIIF.Manifests.Serializer.Editor.Maui;assembly=IIIF.Manifest.Serializer.Net.Editor.Maui" ...>
    <editor:EditorToolbar UndoCommand="{Binding UndoCommand}" SaveCommand="{Binding SaveCommand}">
        <editor:ManifestEditor Manifest="{Binding Manifest}" />
    </editor:EditorToolbar>
</ContentPage>
```

For restricted images, set `ManifestEditor.Viewer.Connection`. The editor listens to its manifest, so set `Manifest` to null if
the manifest is used for longer than the editor.

[↑ Back to top](#contents)

## Layout

| Width | `ManifestEditor` | `EditorToolbar` |
| --- | --- | --- |
| Below 600 | Tabs for the canvas, the structure, and the inspector | Floats at the bottom, with Save at the top end |
| 600 to 999 | Tree above the inspector, next to the canvas | Bar at the top |
| From 1000 | Tree, canvas, and inspector side by side | Bar at the top |

`Inspector` takes any view. Without one, its tab or column isn't there. In narrow windows, the editor leaves space at the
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

For Undo and Redo, bind `UndoCommand` and `RedoCommand` of an [`EditHistory`](../Core/README.md#undo-and-redo).

[↑ Back to top](#contents)

## What is missing

- There are no commands for adding images, checking, and saving (issue #40). Until then, an application has to bring its own.
- The file and photo picker for local images is still open in issue #42. It needs the add-image flow of #40 to hand the file to.
- There is no inspector, also part of #40.
- The viewer doesn't notice changes inside a manifest that it shows, unlike the tree. A canvas that is added or moved
  shows up in the viewer only after `Manifest` is assigned again.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `ManifestEditor` | control | Canvas, tree, and inspector with one selection. | `Manifest`, `Inspector`, `Selection`, `Viewer`, `Texts` |
| `ManifestEditorTexts` | record | Names of the tabs. | `Canvas`, `Structure`, `Inspector` |
| `EditorToolbar` | control | Commands around a view. | `Body`, `UndoCommand`, `RedoCommand`, `AddImageCommand`, `ValidateCommand`, `ExportCommand`, `SaveCommand`, `AccentColor`, `Texts` |
| `EditorToolbarTexts` | record | Texts of the buttons. | `Undo`, `Redo`, `AddImage`, `Validate`, `Export`, `Save`, `More`, `Cancel` |

Internal: `TreeList` and `TreeRow` (a tree as an indented list, since MAUI has no tree view), and `IconButton`.

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    EditorToolbar --> ManifestEditor
    ManifestEditor --> IiifManifestViewer
    ManifestEditor --> TreeList
    ManifestEditor --> Inspector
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
- [SDK_VERSIONING_GUIDE.md, Round 28](../../SDK_VERSIONING_GUIDE.md) for the design decisions
