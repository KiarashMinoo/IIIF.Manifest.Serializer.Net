# Viewer.Core

## Contents

- [Overview](#overview)
- [Usage](#usage)
- [How an image is requested](#how-an-image-is-requested)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [Package Dependencies](#package-dependencies)
- [See Also](#see-also)

## Overview

The `IIIF.Manifest.Serializer.Net.Viewer.Core` NuGet package turns an Image API service into what a
viewer has to request: pyramid levels, tiles, and image URLs. It supports Image API 2.0, 2.1, and 3.0,
and doesn't draw, decode, or cache anything. Source: `viewer/IIIF.Manifest.Serializer.Net.Viewer.Core`,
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
    if (image.Service is null) continue; // a plain image file: load image.Resource.Id instead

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

## How an image is requested

| Service | Result |
| --- | --- |
| Lists `tiles`, at any compliance level | One `PyramidLevel` per scale factor. `sizes` become `Renditions`, usable as placeholders. |
| Level 1 or 2 without `tiles`, or `regionByPx` plus `sizeByW` (2.x) / `sizeByWh` (3.0) among its extra features | A computed grid of `FallbackTileSize` tiles (512 px, less if the server's limits require it), with scale factors 1, 2, 4, ... until one tile covers the image. |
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
| `ImageTileSource` | class | Pyramid, tiles, and renditions of one image. | `FromService`, `FromInfoJson`, `Id`, `Size`, `Version`, `ComplianceLevel`, `IsTiled`, `Levels`, `Renditions`, `SelectLevel`, `SelectRendition`, `GetTile`, `GetTiles` |
| `TileSourceResolver` | class | Creates a tile source from an embedded service, fetching `info.json` if needed. | `ResolveAsync`, `RequiresInfoJson` |
| `IImageInfoProvider` | interface | Fetches `info.json`. | `GetInfoJsonAsync` |
| `HttpImageInfoProvider` | class | `IImageInfoProvider` over a caller-owned `HttpClient`. | `GetInfoJsonAsync` |
| `CanvasImageExtensions` | static class | Finds the images painted on a `Canvas`, looking inside `SpecificResource` and the default item of a `Choice`. | `GetPaintedImages` |
| `CanvasImage` | record | A painted image. | `Annotation`, `Resource`, `Service` |
| `TileSourceOptions` | record | Client-side choices. | `Format` (JPEG), `Quality` (`default`), `FallbackTileSize` (512) |
| `PyramidLevel` | record | One resolution. | `ScaleFactor`, `Size`, `TileSize`, `Columns`, `Rows` |
| `ImageTile` | record | One tile. | `Key`, `Region`, `Size`, `Url` |
| `TileKey` | record struct | Tile position, usable as a cache key within one image. | `ScaleFactor`, `Column`, `Row` |
| `ImageRendition` | record | The whole image at one size. | `Size`, `Url` |
| `PixelSize`, `PixelRegion` | record structs | Integer pixel geometry. | `Width`, `Height`, `X`, `Y` |
| `ImageApiVersion` | enum | Image API major version. | `V2`, `V3` |
| `ImageApiComplianceLevel` | enum | Advertised compliance level. | `Level0`, `Level1`, `Level2` |

Internal: `ImageServiceDescriptor` (version, level, and feature detection) and `ImageRequestUrlBuilder`
(canonical URLs).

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

[↑ Back to top](#contents)

## Package Dependencies

`IIIF.Manifest.Serializer.Net`, at the same version. Nothing else.

[↑ Back to top](#contents)

## See Also

- [`Service`](../../Properties/Services/README.md), the Image API service descriptor this package reads
- [Viewer.Skia](../Skia/README.md), the rendering engine built on this package
- [SDK_VERSIONING_GUIDE.md, Round 20](../../SDK_VERSIONING_GUIDE.md) for the design decisions
