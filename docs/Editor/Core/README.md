# Editor.Core

## Contents

- [Overview](#overview)
- [Usage](#usage)
- [Finding what was clicked](#finding-what-was-clicked)
- [Selection](#selection)
- [Trees](#trees)
- [Editing the ranges](#editing-the-ranges)
- [Undo and redo](#undo-and-redo)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [Package Dependencies](#package-dependencies)
- [See Also](#see-also)

## Overview

`IIIF.Manifest.Serializer.Net.Editor.Core` holds the parts of a manifest editor that don't depend on a UI framework:
finding the annotation under the pointer, a selection that several views share, view models for a tree of the
document and a tree of its ranges, and commands with undo and redo. Source: `editor/IIIF.Manifest.Serializer.Net.Editor.Core`, namespace
`IIIF.Manifests.Serializer.Editor`.

It isn't on nuget.org yet. The property inspector, validation, saving, and the WPF editor follow in issues #40 to #43.

[↑ Back to top](#contents)

## Usage

```csharp
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer;

var selection = new SelectionModel();
using var structure = new StructureTree(manifest, selection); // bind a tree view to structure.Nodes
var history = new EditHistory();                              // and buttons to history.UndoCommand and RedoCommand
using var ranges = new RangeTree(manifest, selection, history); // another tree view to ranges.Nodes

// A click on the canvas, with the viewport of Viewer.Skia:
var point = panZoom.Viewport.ToContent(mouse.X, mouse.Y);
if (navigator.CurrentView!.HitTest(point, tolerance: 8 / panZoom.Viewport.Scale).FirstOrDefault() is { } hit)
{
    selection.Select(hit.Item);
    structure.Reveal(hit.Item);
}
else
{
    selection.Clear();
}

// A new chapter at the top, with the first canvas in it:
var chapter = ranges.Insert(new Structure("https://example.org/range/1", new Label("Chapter 1")), index: 0);
ranges.Insert(new CanvasReference(manifest.Items.First().Id), chapter);

// A new page after the first one. Then it and both steps of the chapter are taken back:
history.Execute(EditCommands.Insert(manifest, canvas, 1));
history.Undo();
history.Undo();
history.Undo();
```

[↑ Back to top](#contents)

## Finding what was clicked

`HitTest` returns everything at a point, topmost first. Take the first hit, or go through the list when the user clicks
the same place again.

1. Annotations from `canvas.Annotations` on a part of the canvas.
2. The painted content, such as images.
3. Annotations on the canvas as a whole. They have no place of their own, so they would otherwise cover the images.
4. The canvas.

The result is empty beside the canvases. In a spread, the canvas under the point is the one tested.

- `Region` and `Position` of a hit are in the units of its canvas, as in the manifest. `CanvasPlacement.ToContent`
  turns the region back into what is on screen.
- A `PointSelector` has no size. Pass a `tolerance`, or users can hardly hit it.
- An annotation with an `SvgSelector` isn't found, because the shape isn't evaluated. If it paints something, it counts
  as being on the whole canvas, which is where the viewer draws it.

[↑ Back to top](#contents)

## Selection

`SelectionModel` holds resources, not nodes, so trees and the canvas view can share one. It holds one item until
`AllowsMultiple` is set. `Current` is the item selected last, e.g. for a property panel.

Items are told apart by instance: two ranges can refer to the same canvas, and only the selected entry is marked. To
find the canvas an entry stands for, use `ResourceNode.Target`.

[↑ Back to top](#contents)

## Trees

`StructureTree` shows a manifest or a collection with everything in it. `RangeTree` shows only the ranges and their
canvases.

- Both follow the document, however it is changed. Nodes of resources that are still there are kept, and so are their
  expanded state and the selection. Resources that are gone leave the selection.
- A change is applied before the call that made it returns. Change the document on the UI thread.
- Each change compares the whole document. For many changes in a row, `SetItems` is faster than a loop of `AddItem`.
- `Reveal` expands the nodes above an item. Scrolling to it is up to the view.
- `Dispose` a tree that is closed before its document, which would otherwise keep it alive.
- Ranges that refer to each other by id (2.x) look the same as nested ones (3.0). A range that several others refer to
  is shown in full once. The other places have a node without children whose `Item` is the `RangeReference`.

For a table of contents to read rather than edit, use
[`GetTableOfContents`](../../Viewer/Core/README.md#table-of-contents), which hides ranges as their `behavior` asks.

[↑ Back to top](#contents)

## Editing the ranges

`RangeTree` can `Insert`, `Remove`, and `Move` nodes. Indices are positions among the nodes of the tree; for `Move`, the
position after the move.

- It keeps to the style the manifest had when the tree was created. If ranges refer to each other by id, a new one is added to
  `Manifest.Structures` and its parent gets a reference. Otherwise it is nested in its parent.
- `Remove` also removes the ranges below, unless another range refers to them, and references to what was removed.
  Canvases stay in the manifest.
- `CanMove` says whether a node can be dropped somewhere. A range can't be moved into itself or a range below it, and
  only ranges can be at the top. A range that several others refer to can't be moved there, since it would still be shown
  below the others.
- All changes go through the model, so [change tracking](../../CHANGE_TRACKING.md) sees them. Moving a node and then
  moving it back among the same siblings leaves `HasChanges` false.
- With an `EditHistory`, each call is one step to undo.

[↑ Back to top](#contents)

## Undo and redo

`EditHistory` runs commands and remembers them. `EditCommands` creates the common ones:

| For | Commands |
| --- | --- |
| Canvases, and the items of collections, canvases, and annotation pages | `Insert`, `Remove`, `Move` |
| Images and other annotations of a canvas | `AddAnnotation` |
| Metadata | `InsertMetadata`, `RemoveMetadata`, `MoveMetadata`, `ReplaceMetadata` |
| Properties | `SetLabel`, `SetSummary`, `SetRights`, `SetRequiredStatement`, and `Set` for others whose setter can restore the old value |
| Ranges | The methods of a `RangeTree` that was created with the history |
| Several commands as one step | `Group` |

- Make every change through the history of the document. Changes made past it can't be undone, and the order of items may
  differ after undoing the ones before them.
- Removing a canvas also removes the references to it from the ranges, in the same step. `Start` and `StartCanvas` stay.
- To change a metadata entry, replace it with a new one. Changes inside the old entry can't be undone.
- A command without effect, such as setting the same rights again, isn't remembered. `Execute` returns false for it.
- The history keeps 100 steps, or as many as `maxDepth` says.
- Undoing a removal puts the same object back, but doesn't select it again. Its tree node is a new one, and collapsed.
- Use the history on the UI thread, and not from an event of the document: `Execute`, `Undo`, and `Redo` throw an
  `InvalidOperationException` there. An inspector must therefore not write a value back when it is told about a change.

For changes that come in quick succession, pass `coalesce: true`. Changes of the same property, or of the same metadata
entry, are then one step until `EndCoalescing`:

```csharp
void OnDrag(int width) =>
    history.Execute(EditCommands.Set(canvas, nameof(canvas.Width), () => canvas.Width, x => canvas.SetWidth(x!.Value), width), coalesce: true);

void OnPointerReleased() => history.EndCoalescing();
```

The canvas needs to have a width already. Undoing calls the setter with the old value, which is null if there was none, and
setters for numbers and dates, such as `SetWidth`, `SetDuration`, and `SetNavDate`, can't store that. Don't use `Set` for
such a property while it is empty. Lists without a setter, such as `Behavior`, have no command yet.

The history and [change tracking](../../CHANGE_TRACKING.md) don't know each other. `HasChanges` is false exactly when the
document is as it was last accepted: after undoing everything, or, if `AcceptChanges()` was called on saving, after undoing or
redoing back to that point. Call `EndCoalescing` when saving too, or the next change may join the step before it.

Implement `IEditCommand` for other changes. `Do` is also called for redo, and has to put the same objects back then,
because later commands refer to them.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `CanvasHitTester` | static class | Finds what is at a point of a `CanvasView`. | `HitTest` |
| `CanvasHit` | record | Something found at a point. | `Item`, `Canvas`, `Page`, `Annotation`, `Region`, `Position` |
| `SelectionModel` | class | The selected resources. | `Items`, `Current`, `AllowsMultiple`, `Contains`, `Select`, `Add`, `Remove`, `Toggle`, `Clear`, `Changed` |
| `ResourceTree` | abstract class | What both trees have in common. | `Nodes`, `Selection`, `Find`, `Reveal`, `Dispose` |
| `StructureTree` | class | A manifest or collection with everything in it. | `Root` |
| `RangeTree` | class | The ranges of a manifest, editable. | `Insert`, `Remove`, `CanMove`, `Move` |
| `ResourceNode` | class | A node of a tree, for data binding. | `Item`, `Entry`, `Parent`, `Children`, `Label`, `Target`, `IsExpanded`, `IsSelected` |
| `EditHistory` | class | Runs commands, and undoes and redoes them. | `Execute`, `Undo`, `Redo`, `UndoCommand`, `RedoCommand`, `CanUndo`, `CanRedo`, `EndCoalescing`, `Clear`, `MaxDepth` |
| `EditCommands` | static class | Creates commands. | See [Undo and redo](#undo-and-redo) |
| `IEditCommand` | interface | A change that can be taken back. | `Do`, `Undo`, `TryMerge` |

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    CanvasView -->|HitTest| CanvasHit
    CanvasHit -->|Item| SelectionModel
    StructureTree <-->|IsSelected| SelectionModel
    RangeTree <-->|IsSelected| SelectionModel
    RangeTree -->|Insert, Remove, Move| EditHistory
    EditCommands -->|Execute| EditHistory
    EditHistory -->|Do, Undo| Manifest
    Manifest -.->|PropertyChanged| StructureTree
    Manifest -.->|PropertyChanged| RangeTree
```

[↑ Back to top](#contents)

## Package Dependencies

`IIIF.Manifest.Serializer.Net` and `IIIF.Manifest.Serializer.Net.Viewer.Core`. It doesn't need Viewer.Skia.

[↑ Back to top](#contents)

## See Also

- [Viewer.Core](../../Viewer/Core/README.md), for `CanvasView` and `CanvasNavigator`
- [Viewer.Skia](../../Viewer/Skia/README.md), for the viewport that turns screen positions into content coordinates
- [Change tracking](../../CHANGE_TRACKING.md)
