# PhysicalDimensions.Viewer

The `IIIF.Manifest.Serializer.Net.PhysicalDimensions.Viewer` package adds a scale bar to the viewers for WPF and .NET MAUI. It is a
plug-in: it depends on [PhysicalDimensions](../PhysicalDimensions/README.md) and [Viewer.Skia](../../Viewer/Skia/README.md), and the
viewers don't depend on it. Source: `extensions/IIIF.Manifest.Serializer.Net.PhysicalDimensions.Viewer`, namespace
`IIIF.Manifests.Serializer.Extensions`.

## Contents

- [Usage](#usage)
- [Behavior](#behavior)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [See Also](#see-also)

## Usage

The same line works for both controls, and for the `Viewer` of an editor:

```csharp
using IIIF.Manifests.Serializer.Extensions;

viewer.Overlays.Add(new ScaleBar());
```

In WPF also in XAML:

```xml
<iiif:IiifManifestViewer xmlns:ext="clr-namespace:IIIF.Manifests.Serializer.Extensions;assembly=IIIF.Manifest.Serializer.Net.PhysicalDimensions.Viewer">
    <iiif:IiifManifestViewer.Overlays>
        <ext:ScaleBar MaxLength="200" />
    </iiif:IiifManifestViewer.Overlays>
</iiif:IiifManifestViewer>
```

[↑ Back to top](#contents)

## Behavior

- The bar is 1, 2, or 5 times a power of ten long, and at most `MaxLength`. It changes with the zoom.
- It shows mm, cm, or m, or inches if the canvas uses them. `UseInches` overrides that.
- Nothing is drawn if a visible canvas has no Physical Dimensions service, or if the scales of the visible canvases differ by more than 2 %
  on screen. A single bar would be wrong for some of them.
- The bar is only as good as the numbers in the manifest. The registry warns that they are often unreliable.
- It is at the bottom left, where the viewer also shows messages. `Margin` moves it.
- To show the scale in another way, call `Measure` from your own `IViewerOverlay`.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `ScaleBar` | class | The overlay. | `Color`, `Background`, `MaxLength` (160), `Margin` (16), `UseInches`, `Measure`, `Paint` |
| `ScaleBarLength` | record struct | What the bar says. | `Value`, `Unit`, `Pixels` |

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    App[Application] -->|Overlays.Add| Viewer[IiifManifestViewer]
    Viewer -->|IViewerOverlay.Paint| ScaleBar
    ScaleBar -->|PhysicalDimensions| Canvas
    ScaleBar --> SKCanvas
```

[↑ Back to top](#contents)

## See Also

- [../PhysicalDimensions/README.md](../PhysicalDimensions/README.md) - the service itself
- [../../Viewer/README.md](../../Viewer/README.md) - the viewers

[↑ Back to top](#contents)
