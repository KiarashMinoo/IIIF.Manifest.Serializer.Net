# PhysicalDimensions

The `IIIF.Manifest.Serializer.Net.PhysicalDimensions` package says how large the object on a canvas is in reality. It models the
[Physical Dimensions service](https://iiif.io/api/annex/services/#physical-dimensions) of the IIIF registry. The package only depends on
the core SDK, which doesn't know it. Source: `extensions/IIIF.Manifest.Serializer.Net.PhysicalDimensions`, namespace
`IIIF.Manifests.Serializer.Extensions`.

To show a scale bar in a viewer, see [PhysicalDimensions.Viewer](../PhysicalDimensions.Viewer/README.md).

## Contents

- [Usage](#usage)
- [Behavior](#behavior)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [See Also](#see-also)

## Usage

```csharp
using IIIF.Manifests.Serializer.Extensions;

// 4000 x 6000 units at 0.0025 inches each: 10 x 15 inches
canvas.SetPhysicalDimensions(0.0025, PhysicalUnit.Inch);

PhysicalSize? size = canvas.PhysicalSize;                                  // 10 x 15 in
PhysicalSize? metric = size?.ConvertTo(PhysicalUnit.Centimeter);           // 25.4 x 38.1 cm
double? scale = canvas.PhysicalDimensions?.PhysicalScale;                  // 0.0025
```

```json
"service": [
  {
    "@context": "http://iiif.io/api/annex/services/physdim/1/context.json",
    "profile": "http://iiif.io/api/annex/services/physdim",
    "physicalScale": 0.0025,
    "physicalUnits": "in"
  }
]
```

[↑ Back to top](#contents)

## Behavior

- The service is one of the `Service` entries of the canvas, so `IiifSerializer` reads and writes it in Presentation 2.x and 3.0 even in
  an application without this package. There is no `Register()`.
- The core SDK reads services that it doesn't know as `Service`. `PhysicalDimensions` turns such an entry into a
  `PhysicalDimensionsService`, which is a copy. Use `SetPhysicalDimensions` for changes.
- `PhysicalDimensions` is null if the scale isn't a positive number or the unit isn't `mm`, `cm`, or `in`. The entry itself stays in the document.
- `SetPhysicalDimensions` replaces an earlier entry and keeps all other services. Change tracking reports it like any other service.
- Only canvases are covered. The registry also allows the service on an image service, where it describes the pixels of that image.
- Presentation 4.0, which is still a draft, replaces this service with the property `spatialScale`. This package doesn't read or write it.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `PhysicalDimensionsExtensions` | static class | Extension members of `Canvas`. | `PhysicalDimensions`, `PhysicalSize`, `SetPhysicalDimensions`, `RemovePhysicalDimensions` |
| `PhysicalDimensionsService` | class | The service. | `PhysicalScale`, `PhysicalUnits`, `MillimetersPerCanvasUnit`, `Profile` |
| `PhysicalSize` | record struct | The real size of a canvas. | `Width`, `Height`, `Unit`, `ConvertTo` |
| `PhysicalUnit` | class | The allowed units. | `Millimeter`, `Centimeter`, `Inch`, `Millimeters`, `TryParse` |

[↑ Back to top](#contents)

## Diagrams

```mermaid
classDiagram
    PhysicalDimensionsExtensions ..> PhysicalDimensionsService : reads and sets
    PhysicalDimensionsExtensions ..> PhysicalSize : calculates
    PhysicalDimensionsService --> PhysicalUnit
    PhysicalSize --> PhysicalUnit
    Canvas o-- IBaseService : Service
    IBaseService <|.. PhysicalDimensionsService
```

[↑ Back to top](#contents)

## See Also

- [../README.md](../README.md) - all extension packages
- [../../SDK_VERSIONING_GUIDE.md](../../SDK_VERSIONING_GUIDE.md) - Round 35

[↑ Back to top](#contents)
