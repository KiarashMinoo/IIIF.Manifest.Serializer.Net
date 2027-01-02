# Annotations.Viewer

The `IIIF.Manifest.Serializer.Net.Annotations.Viewer` package shows where the annotations of a canvas are, such as comments, tags, and
transcriptions, in the viewers for WPF and .NET MAUI. It is a plug-in: it depends on [Viewer.Skia](../../Viewer/Skia/README.md), and the
viewers don't depend on it. Source: `extensions/IIIF.Manifest.Serializer.Net.Annotations.Viewer`, namespace
`IIIF.Manifests.Serializer.Extensions`.

## Contents

- [Usage](#usage)
- [Behavior](#behavior)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [See Also](#see-also)

## Usage

```csharp
using IIIF.Manifests.Serializer.Extensions;

var overlay = new AnnotationOverlay();
viewer.Overlays.Add(overlay);
```

To show what an annotation says when it is clicked, in WPF with a `TextBlock` called `Comment`:

```csharp
viewer.ContentClicked += (_, e) =>
{
    var index = viewer.Overlays.IndexOf(overlay);
    if (index < 0) return; // the marks are hidden

    overlay.Selected = overlay.HitTest(e.View, e.Point, 8 / e.Scale).FirstOrDefault();
    Comment.Text = overlay.Selected?.GetText();
    viewer.Overlays[index] = overlay; // draws it again
};
```

A `TextBlock` is left-to-right by default, which puts mixed text such as «کشتی (boat)» in the wrong order. Set its `FlowDirection` to
`RightToLeft` for Persian or Arabic.

In MAUI the event is `ContentTapped`. Set `e.Handled = true` if something was hit, so that the tap doesn't turn the page.

To show only some of them:

```csharp
overlay.Filter = annotation => annotation.Motivations.Contains("commenting");
```

[↑ Back to top](#contents)

## Behavior

- It marks rectangles (`xywh`, also in the URL of the target), points, and the shapes of an `SvgSelector`: `path`, `polygon`, `polyline`,
  `rect`, `circle`, `ellipse`, and `line`. An SVG with `transform` isn't shown, because its place would be wrong.
- If a target has both an outline and a rectangle, it marks the outline, or the rectangle if the SVG can't be shown.
- Annotations on a canvas as a whole have no place to mark. List them from `canvas.Annotations`.
- Annotation pages that the manifest only links to aren't downloaded, so their annotations don't show.
- The overlay doesn't draw text. SkiaSharp alone can't lay out Persian or Arabic, and the text controls of WPF and MAUI can.
- `HitTest` returns the smallest annotation first, so that a word is found before the line around it.
- The shapes are read once per view. Call `Refresh()` on the overlay after changing annotations.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `AnnotationOverlay` | class | The overlay. | `Color`, `SelectedColor`, `FillOpacity` (0.15), `StrokeWidth` (2), `Selected`, `Filter`, `HitTest`, `Refresh`, `Paint` |
| `AnnotationTextExtensions` | static class | What an annotation says, as plain text. | `GetText` |

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    App[Application] -->|Overlays.Add| Viewer[IiifManifestViewer]
    Viewer -->|IViewerOverlay.Paint| AnnotationOverlay
    Viewer -->|click or tap| App
    App -->|HitTest| AnnotationOverlay
    AnnotationOverlay -->|Annotations| Canvas
    AnnotationOverlay --> SKCanvas
```

[↑ Back to top](#contents)

## See Also

- [../../Nodes/Contents/Annotation/README.md](../../Nodes/Contents/Annotation/README.md) - the annotations themselves
- [../../Viewer/README.md](../../Viewer/README.md) - the viewers

[↑ Back to top](#contents)
