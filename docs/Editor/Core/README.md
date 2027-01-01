# Editor.Core

## Contents

- [Overview](#overview)
- [Usage](#usage)
- [Finding what was clicked](#finding-what-was-clicked)
- [Selection](#selection)
- [Trees](#trees)
- [Editing the ranges](#editing-the-ranges)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [Package Dependencies](#package-dependencies)
- [See Also](#see-also)

## Overview

`IIIF.Manifest.Serializer.Net.Editor.Core` holds the parts of a manifest editor that don't depend on a UI framework:
finding the annotation under the pointer, a selection that several views share, and view models for a tree of the
document and a tree of its ranges. Source: `editor/IIIF.Manifest.Serializer.Net.Editor.Core`, namespace
`IIIF.Manifests.Serializer.Editor`.

It isn't on nuget.org yet. Undo, validation, and the WPF and MAUI editors follow in issues #39 to #43.

[↑ Back to top](#contents)

## Usage

```csharp
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer;

var selection = new SelectionModel();
using var structure = new StructureTree(manifest, selection); // bind a tree view to structure.Nodes
using var ranges = new RangeTree(manifest, selection);        // and another one to ranges.Nodes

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

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    CanvasView -->|HitTest| CanvasHit
    CanvasHit -->|Item| SelectionModel
    StructureTree <-->|IsSelected| SelectionModel
    RangeTree <-->|IsSelected| SelectionModel
    RangeTree -->|Insert, Remove, Move| Manifest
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
