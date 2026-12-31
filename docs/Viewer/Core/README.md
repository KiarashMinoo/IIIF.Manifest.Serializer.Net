# Viewer.Core

## Contents

- [Overview](#overview)
- [Usage](#usage)
- [Paging through canvases](#paging-through-canvases)
- [Table of contents](#table-of-contents)
- [How an image is requested](#how-an-image-is-requested)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [Package Dependencies](#package-dependencies)
- [See Also](#see-also)

## Overview

The `IIIF.Manifest.Serializer.Net.Viewer.Core` NuGet package holds the parts of a viewer that don't
depend on how it draws. It turns an Image API service into what has to be requested (pyramid levels, tiles,
and image URLs), arranges canvases into pages, spreads, or a scroll, and builds the table of contents. It
supports Image API 2.0, 2.1, and 3.0, and doesn't draw or decode anything. Source: `viewer/IIIF.Manifest.Serializer.Net.Viewer.Core`,
namespace `IIIF.Manifests.Serializer.Viewer`.

[↑ Back to top](#contents)

## Usage

```csharp
using IIIF.Manifests.Serializer;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer;

var manifest = IiifSerializer.DeserializeManifest(json);
var canvas = manifest.Items.OfType<Canvas>().First();
var resolver = new TileSourceResolver(new HttpImageInfoProvider(httpClient));

foreach (var image in canvas.GetPaintedImages())
{
    if (image.Service is null) continue; // a plain image file, see ImageTileSource.FromImageFile

    // Fetches info.json only when the embedded service block is incomplete.
    var source = await resolver.ResolveAsync(image.Service);

    if (source.IsTiled)
    {
        var level = source.SelectLevel(scale); // screen pixels per image pixel
        foreach (var tile in source.GetTiles(level, viewport))
            Draw(tile.Url, tile.Region);
    }
    else
    {
        Draw(source.SelectRendition(scale)!.Url);
    }
}
```

With an `info.json` document at hand, call `ImageTileSource.FromInfoJson(json)`.

[↑ Back to top](#contents)

## Paging through canvases

`CanvasNavigator` knows which canvases are shown together and which one is current. `CanvasImageLoader`
turns them into images with a place, ready for the `ImageRenderer` of [Viewer.Skia](../Skia/README.md).

```csharp
var navigator = new CanvasNavigator(manifest);
var loader = new CanvasImageLoader(new TileSourceResolver(new HttpImageInfoProvider(httpClient)));

navigator.CurrentChanged += async (_, _) => await ShowAsync();
await ShowAsync();

async Task ShowAsync()
{
    if (navigator.CurrentView is not { } view) return; // a manifest without canvases

    var images = await loader.LoadAsync(view.Canvases);
    if (view != navigator.CurrentView) return; // the user has moved on

    renderer.SetImages(images);
    panZoom.SetContentSize(view.Width, view.Height);
    loader.Preload(navigator.GetAdjacentCanvases());
}

nextButton.Click += (_, _) => navigator.GoToNext();
```

| `behavior` (3.0) or `viewingHint` (2.x) | Views |
| --- | --- |
| None, `individuals`, `unordered` | One canvas each. |
| `paged` | The first page alone, then two facing pages each. A `facing-pages` canvas is shown alone. A `non-paged` canvas is skipped by `GoToNext` and `GoToPrevious`, but `GoTo` opens it. |
| `continuous` | A single view with all canvases. `GoToNext` moves to the next canvas within it; scroll there with `panZoom.ShowRegion(navigator.CurrentCanvas!.Bounds)` instead of loading again. |

- `viewingDirection` arranges canvases left to right, right to left, top to bottom, or bottom to top.
- Canvases in one view are scaled to the same height, or width when stacked, since the units of different
  canvases are unrelated.
- The first range with the behavior `sequence` replaces the order of the manifest. Pass another range to the
  constructor to show only that range, with its own behavior and direction.
- Pass a `layoutMode` to override the manifest, e.g. for single pages on a narrow screen.
- For a long scroll, load only `view.FindCanvases(panZoom.Viewport.VisibleRegion)`, and repeat that as the
  user moves.
- `Preload` fetches `info.json` documents, not tiles.
- If one image can't be resolved, `LoadAsync` throws. To show the other page of a spread anyway, load each
  canvas on its own.

An image goes where its annotation's `xywh` target says, or fills the canvas. Not covered: cropping or
rotating the image itself (`ImageApiSelector` on the body), and ranges in external documents.

[↑ Back to top](#contents)

## Table of contents

```csharp
foreach (var entry in manifest.GetTableOfContents()) AddNode(entry.Range.Label, entry.Children);

// When an entry is selected:
if (entry.Target is { } target && navigator.GoTo(target.CanvasId) && target.Region is { } region)
    zoomTo = navigator.CurrentCanvas!.ToContent(region); // panZoom.ShowRegion(zoomTo) once the view is shown
```

- Nested 3.0 ranges and 2.x ranges that refer to each other by id give the same tree.
- A range without a label is left out, and its children move up. Ranges with the behavior `no-nav`,
  `sequence`, or `thumbnail-nav` are left out with everything below them.
- A single 2.x range with the viewing hint `top` is replaced by its children. Several of them are alternative
  structures, and all are returned.

[↑ Back to top](#contents)

## How an image is requested

| Service | Result |
| --- | --- |
| Lists `tiles`, at any compliance level | One `PyramidLevel` per scale factor. `sizes` become `Renditions`, usable as placeholders. |
| Level 1 or 2 without `tiles`, or `regionByPx` plus `sizeByW` (2.x) / `sizeByWh` (3.0) among its extra features | A computed grid of `FallbackTileSize` tiles (512 px, less if the server's limits require it), with scale factors 1, 2, 4, ... until one tile covers the image. |
| A plain image file (`ImageTileSource.FromImageFile`) | Not tiled. The file itself is the only entry in `Renditions`. |
| Level 0 without `tiles` | Not tiled. `Renditions` holds the listed `sizes`, smallest first, then the largest size the server delivers. Show them in order for progressive loading. |

URLs use the canonical syntax of the service's version: `w,` and `full` for 2.x, `w,h` and `max` for
3.0. The exception is the computed grid on a 3.0 level 1 service without `sizeByWh`, which uses `w,`.

Things to know:

- `ImageResource.Width`/`Height` are not used for tiles. When a 3.0 manifest omits them, the core SDK
  fills in the canvas size, which isn't the image's pixel size.
- A failed `info.json` request throws from `ResolveAsync`. To handle authentication, configure the
  `HttpClient` or implement `IImageInfoProvider`.
- Image API 1.x services throw `NotSupportedException`.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `ImageTileSource` | class | Pyramid, tiles, and renditions of one image. | `FromService`, `FromInfoJson`, `FromImageFile`, `Id`, `Size`, `Version`, `ComplianceLevel`, `IsTiled`, `Levels`, `Renditions`, `SelectLevel`, `SelectRendition`, `GetTile`, `GetTiles` |
| `TileSourceResolver` | class | Creates a tile source from an embedded service, fetching `info.json` if needed. | `ResolveAsync`, `RequiresInfoJson` |
| `IImageInfoProvider` | interface | Fetches `info.json`. | `GetInfoJsonAsync` |
| `HttpImageInfoProvider` | class | `IImageInfoProvider` over a caller-owned `HttpClient`. | `GetInfoJsonAsync` |
| `CanvasImageExtensions` | static class | Finds the images painted on a `Canvas`, looking inside `SpecificResource` and the default item of a `Choice`. | `GetPaintedImages` |
| `CanvasImage` | record | A painted image. | `Annotation`, `Resource`, `Service`, `Bounds` |
| `CanvasNavigator` | class | Groups canvases into views and keeps track of the current one. | `LayoutMode`, `ViewingDirection`, `Canvases`, `Views`, `CurrentIndex`, `CurrentView`, `CurrentCanvas`, `GoToNext`, `GoToPrevious`, `GoTo`, `CanGoToNext`, `CanGoToPrevious`, `GetAdjacentCanvases`, `CurrentChanged` |
| `CanvasLayoutMode` | enum | How canvases are presented. | `Individuals`, `Paged`, `Continuous` |
| `CanvasView` | class | The canvases shown together. | `Canvases`, `Width`, `Height`, `IsInPageOrder`, `FindCanvases` |
| `CanvasPlacement` | record | A canvas and its place in a view. | `Canvas`, `Index`, `Bounds`, `ToContent` |
| `CanvasImageLoader` | class | Resolves and places the images of canvases, and keeps them. | `LoadAsync`, `Preload` |
| `PlacedImage` | record | An image and its place in the content. | `Source`, `Bounds` |
| `TableOfContents` | static class | Builds the navigation tree from the ranges. | `GetTableOfContents` |
| `TableOfContentsEntry` | record | A chapter or section. | `Range`, `Target`, `Canvases`, `Children` |
| `CanvasTarget` | record | A canvas, or a part of one. | `CanvasId`, `Region` |
| `ContentRegion` | record struct | A rectangle in canvas or view coordinates. | `X`, `Y`, `Width`, `Height` |
| `TileSourceOptions` | record | Client-side choices. | `Format` (JPEG), `Quality` (`default`), `FallbackTileSize` (512) |
| `PyramidLevel` | record | One resolution. | `ScaleFactor`, `Size`, `TileSize`, `Columns`, `Rows` |
| `ImageTile` | record | One tile. | `Key`, `Region`, `Size`, `Url` |
| `TileKey` | record struct | Tile position, usable as a cache key within one image. | `ScaleFactor`, `Column`, `Row` |
| `ImageRendition` | record | The whole image at one size. | `Size`, `Url` |
| `PixelSize`, `PixelRegion` | record structs | Integer pixel geometry. | `Width`, `Height`, `X`, `Y` |
| `ImageApiVersion` | enum | Image API major version. | `V2`, `V3` |
| `ImageApiComplianceLevel` | enum | Advertised compliance level. | `Level0`, `Level1`, `Level2` |

Internal: `ImageServiceDescriptor` (version, level, and feature detection), `ImageRequestUrlBuilder`
(canonical URLs), `CanvasViewBuilder` (pairing and arranging pages), `RangeTree` (links between ranges),
`CanvasGeometry` (canvas sizes and `xywh` fragments), and `BehaviorExtensions`.

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    Canvas -->|GetPaintedImages| CanvasImage
    CanvasImage -->|Service| TileSourceResolver
    TileSourceResolver -.->|only if incomplete| IImageInfoProvider
    TileSourceResolver --> ImageTileSource
    ImageTileSource -->|SelectLevel| PyramidLevel
    PyramidLevel -->|GetTiles| ImageTile
    ImageTileSource -->|SelectRendition| ImageRendition
```

```mermaid
flowchart LR
    Manifest --> CanvasNavigator
    Manifest -->|GetTableOfContents| TableOfContentsEntry
    TableOfContentsEntry -->|Target| CanvasNavigator
    CanvasNavigator -->|CurrentView| CanvasView
    CanvasView -->|CanvasPlacement| CanvasImageLoader
    CanvasNavigator -.->|GetAdjacentCanvases, preload| CanvasImageLoader
    CanvasImageLoader --> PlacedImage
```

[↑ Back to top](#contents)

## Package Dependencies

`IIIF.Manifest.Serializer.Net`, at the same version. Nothing else.

[↑ Back to top](#contents)

## See Also

- [`Service`](../../Properties/Services/README.md), the Image API service descriptor this package reads
- [Viewer.Skia](../Skia/README.md), the rendering engine built on this package
- [SDK_VERSIONING_GUIDE.md, Rounds 20 and 22](../../SDK_VERSIONING_GUIDE.md) for the design decisions
