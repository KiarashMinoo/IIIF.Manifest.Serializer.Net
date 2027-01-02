# Viewer.Skia

## Contents

- [Overview](#overview)
- [Usage](#usage)
- [Panning and zooming](#panning-and-zooming)
- [Loading and caching](#loading-and-caching)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [Package Dependencies](#package-dependencies)
- [See Also](#see-also)

## Overview

The `IIIF.Manifest.Serializer.Net.Viewer.Skia` NuGet package draws the tile sources of
[Viewer.Core](../Core/README.md) with SkiaSharp and keeps track of pan and zoom. It contains no control:
a WPF, MAUI, or other host supplies the drawing surface and the input events. Source:
`viewer/IIIF.Manifest.Serializer.Net.Viewer.Skia`, namespace `IIIF.Manifests.Serializer.Viewer.Skia`.

[↑ Back to top](#contents)

## Usage

`PanZoomController` turns input into a `Viewport`, and `ImageRenderer` draws that viewport. The two don't
know each other.

```csharp
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;

var panZoom = new PanZoomController();
var renderer = new ImageRenderer(new HttpImageDataProvider(httpClient));
panZoom.ViewportChanged += (_, _) => InvalidateSurface();
renderer.RepaintNeeded += (_, _) => RunOnUiThread(InvalidateSurface); // raised on background threads

// Show an image that fills a IIIF canvas. Everything is positioned in canvas coordinates.
var width = canvas.Width!.Value;
var height = canvas.Height!.Value;
renderer.SetImages([new PlacedImage(tileSource, new ContentRegion(0, 0, width, height))]);
panZoom.SetContentSize(width, height);

void OnPaintSurface(SKCanvas surface, SKImageInfo info)
{
    panZoom.SetViewSize(info.Width, info.Height);
    surface.Clear(SKColors.White); // the renderer doesn't clear the background
    renderer.Render(surface, panZoom.Viewport);
}
```

SkiaSharp brings its native library only for Windows and macOS on a plain .NET target. On Linux, add
`SkiaSharp.NativeAssets.Linux` or `SkiaSharp.NativeAssets.Linux.NoDependencies` to the application.

[↑ Back to top](#contents)

## Panning and zooming

| Input | Call |
| --- | --- |
| Mouse wheel, zoom buttons | `ZoomAt(factor, x, y)`; the content under that point stays in place |
| Arrow keys | `Pan(dx, dy)` |
| Drag, touch pan | `BeginInteraction(time)`, `Drag(dx, dy, time)` per movement, `EndInteraction(time)` |
| Pinch | The same, plus `ZoomAt(factor, centerX, centerY)` per change |
| Slider, 1:1 button | `ZoomTo(scale)` |
| Jump to a page of a scroll, or to a section | `ShowRegion(region)` |
| Every frame while `Phase` is `Coasting` | `Advance(elapsed)`, until it returns false |

- All positions and distances are in the pixels the content is rendered in. A host that receives
  device-independent units has to convert them first.
- The content can't be dragged past its edges, and is centered where it is smaller than the view.
- By default the scale ranges from fitting the view to 4 screen pixels per content unit. Set both limits,
  and the inertia, in `PanZoomOptions`.
- Resizing the view keeps the center in place, and fits content again that was fitted before.
- The class isn't thread-safe. `Viewport` is an immutable value and can be handed to a render thread.

[↑ Back to top](#contents)

## Loading and caching

Each `Render` selects the pyramid level for the current scale, draws the visible tiles that are cached,
and requests the missing ones, starting at the center of the view. Until they arrive, cached tiles of
other levels fill in.

- Only visible tiles of the current level are requested. Loads that scroll out of view are canceled.
- Tiles are fetched and decoded in the background, 6 at a time from each server (`MaxConcurrentLoads`).
- The cache evicts the least recently used tiles once their decoded size exceeds `CacheBudgetInBytes`
  (256 MiB), but never tiles on screen. If those alone exceed the budget, only the ones closest to the
  center are loaded, and the rest stays blank or low-resolution.
- An image without tiles is drawn from the smallest rendition that is sharp enough, whatever its size:
  a single image larger than the budget is still loaded.
- A failed tile raises `LoadFailed` and isn't requested again until `RetryFailed` or `SetImages` is called. For
  restricted images, see [Viewer.Core](../Core/README.md#restricted-content).
- When the server answers with 429, `HttpImageDataProvider` waits and asks again. The tile counts as loading until then, and
  fails only when the server stays busy. See [Viewer.Core](../Core/README.md#busy-servers).
- `ClearCache` frees the memory at once, e.g. on a low-memory warning.

The host decides on each image's `Bounds`. To show the pages of a manifest, including plain image files, let
`CanvasNavigator` and `CanvasImageLoader` of [Viewer.Core](../Core/README.md#paging-through-canvases) supply
the images.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `PanZoomController` | class | Pan, zoom, and inertia state. | `SetContentSize`, `SetViewSize`, `FitToView`, `ShowRegion`, `BeginInteraction`, `Drag`, `EndInteraction`, `Pan`, `ZoomAt`, `ZoomTo`, `Advance`, `Stop`, `Viewport`, `Phase`, `FitScale`, `MinScale`, `MaxScale`, `ViewportChanged` |
| `PanZoomOptions` | record | Zoom limits and inertia. | `MinScaleRelativeToFit` (1), `MaxScale` (4), `Friction` (4), `MinCoastingSpeed` (20) |
| `PanZoomPhase` | enum | What the controller is doing. | `Idle`, `Interacting`, `Coasting` |
| `Viewport` | record struct | The visible part of the content. | `X`, `Y`, `Scale`, `Width`, `Height`, `IsEmpty`, `VisibleRegion`, `ToContent` |
| `ImageRenderer` | class | Draws images, and loads and caches their tiles. | `SetImages`, `Render`, `RetryFailed`, `ClearCache`, `IsLoading`, `CacheSizeInBytes`, `RepaintNeeded`, `LoadFailed`, `Dispose` |
| `ImageRendererOptions` | record | Resource limits. | `CacheBudgetInBytes` (256 MiB), `MaxConcurrentLoads` (6) |
| `ImageLoadFailedEventArgs` | class | Describes a failed load. | `Source`, `Url`, `Exception` |
| `IImageDataProvider` | interface | Fetches encoded images. | `GetImageDataAsync` |
| `HttpImageDataProvider` | class | `IImageDataProvider` over a caller-owned `HttpClient`. | `GetImageDataAsync` |
| `IViewerOverlay` | interface | Draws something above the images; the controls have a list of them. | `Paint` |
| `IInteractiveOverlay` | interface | An overlay that the user can drag on. | `BeginDrag`, `Drag`, `EndDrag`, `CancelDrag` |
| `OverlayContext` | record | What an overlay is drawn above. | `View`, `Viewport`, `Density` |

Internal: `ImagePieceCache` (the LRU cache), `ImagePiece` and `ImagePieceKey` (a tile or rendition).

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    Input[Input events] --> PanZoomController
    PanZoomController -->|Viewport| ImageRenderer
    ImageTileSource -->|PlacedImage| ImageRenderer
    ImageRenderer -->|missing tiles| IImageDataProvider
    IImageDataProvider -->|decoded tiles| Cache[LRU cache]
    Cache --> ImageRenderer
    ImageRenderer --> SKCanvas
```

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Interacting: BeginInteraction
    Coasting --> Interacting: BeginInteraction
    Interacting --> Coasting: EndInteraction, still moving
    Interacting --> Idle: EndInteraction, at rest
    Coasting --> Idle: slowed down, reached an edge, Pan, or ZoomAt
```

[↑ Back to top](#contents)

## Package Dependencies

- `IIIF.Manifest.Serializer.Net.Viewer.Core`, at the same version
- [SkiaSharp](https://www.nuget.org/packages/SkiaSharp) (MIT)

[↑ Back to top](#contents)

## See Also

- [Viewer.Core](../Core/README.md), which finds the images and computes the tiles
- [Viewer.Wpf](../Wpf/README.md), a WPF control that uses this engine
- [Viewer.Maui](../Maui/README.md), the same for .NET MAUI
- [SDK_VERSIONING_GUIDE.md, Round 21](../../SDK_VERSIONING_GUIDE.md) for the design decisions
