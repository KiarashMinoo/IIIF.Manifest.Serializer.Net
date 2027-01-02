# Annotations.Editor

The `IIIF.Manifest.Serializer.Net.Annotations.Editor` package lets the user draw a rectangle or a polygon on a page in the editors for WPF and
.NET MAUI, and saves it with a text as an annotation in the manifest. It is a plug-in: it depends on [Editor.Core](../../Editor/Core/README.md)
and [Viewer.Skia](../../Viewer/Skia/README.md), and the editors don't depend on it. Source:
`extensions/IIIF.Manifest.Serializer.Net.Annotations.Editor`, namespace `IIIF.Manifests.Serializer.Extensions`.

## Contents

- [Usage](#usage)
- [Behavior](#behavior)
- [What is saved](#what-is-saved)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [See Also](#see-also)

## Usage

The package has no dialog of its own, so the application asks for the text:

```csharp
using IIIF.Manifests.Serializer.Extensions;

var overlays = editor.Viewer.Overlays;
var drawing = new AnnotationDrawing(() => editor.Document, target => AskForTextAsync(target)); // null if the user cancels
drawing.Changed += (_, _) => overlays[overlays.IndexOf(drawing)] = drawing; // draws it again
overlays.Add(new AnnotationOverlay()); // from Annotations.Viewer, shows what is in the manifest
overlays.Add(drawing);

drawing.Tool = AnnotationTool.Polygon; // e.g. from a toggle button; dragging draws now instead of moving the page
```

In MAUI, `target => DisplayPromptAsync("Annotation", "Text")` is enough. For touch, set `Tolerance` to about 24, so that a finger hits the
first corner again, and add a button that calls `Finish`.

Call `Finish`, `RemoveLastCorner`, and `Cancel` for the Enter,
Backspace, and Escape keys, or from buttons. Both editor demos under `examples` show this.

[↑ Back to top](#contents)

## Behavior

- **Rectangle**: drag from one corner to the opposite one. A click draws nothing.
- **Polygon**: click or tap the corners. To finish, click the first corner again, double-click the last one, or call `Finish`. It needs three
  corners that aren't on one line.
- The mouse wheel and two fingers still zoom, also between two corners. Shapes stay on the page where they began.
- The shape stays visible while the user enters the text. Without a text, nothing is added.
- Each annotation is one step of `document.History`, so undo, redo, and `HasChanges` cover it.
- **Only 3.0 documents**: Presentation API 2.x can only refer to annotation lists that are published elsewhere, so saving would lose the
  text. `CanDraw` is false then, and dragging moves the page. The demos offer to set `EditorDocument.Version` to 3.0.

Not covered: changing the shape or text of an existing annotation. To remove one, run `EditCommands.Remove`.

[↑ Back to top](#contents)

## What is saved

An `Annotation` with the motivation `commenting` and a `TextualBody` in `text/plain`. It goes to the page in `Canvas.Annotations` that has
comments already, or else to a new one. Pages without items are left alone, because they stand for a page that has to be downloaded.

| Shape | Target |
| --- | --- |
| Rectangle | `{canvas id}#xywh=x,y,w,h` |
| Polygon | The canvas with two selectors: an `SvgSelector` with the outline, and a `FragmentSelector` with the rectangle around it, for software that doesn't read SVG |

The ids begin with the id of the canvas and end with a random part. The editor itself selects a polygon by the rectangle around it.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `AnnotationDrawing` | class | The overlay the user draws on. | `Tool`, `CanDraw`, `CanFinish`, `Finish`, `RemoveLastCorner`, `Cancel`, `Changed`, `Color`, `StrokeWidth` (2), `Tolerance` (10), `Paint` |
| `AnnotationTool` | enum | What to draw. | `None`, `Rectangle`, `Polygon` |

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    User -->|drag, click| Viewer[IiifManifestViewer]
    Viewer -->|IInteractiveOverlay| AnnotationDrawing
    AnnotationDrawing -->|CanvasTarget| App[application asks for the text]
    App -->|text| AnnotationDrawing
    AnnotationDrawing -->|Annotation| History[document.History]
    History --> Manifest
    Manifest --> AnnotationOverlay
```

[↑ Back to top](#contents)

## See Also

- [../Annotations.Viewer/README.md](../Annotations.Viewer/README.md) - shows the annotations of a manifest
- [../../Editor/README.md](../../Editor/README.md) - the editors
- [../../Editor/Core/README.md](../../Editor/Core/README.md#undo-and-redo) - the history

[↑ Back to top](#contents)
