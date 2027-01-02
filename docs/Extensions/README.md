# Extensions

7 independently-published NuGet packages that currently share the repository version and each add **3.0-only,
spec-defined data** to any `BaseNode<T>` (the core SDK's shared descriptive-property base) via the
core SDK's "additional properties" / extension-data mechanism. None of these packages need to
modify the core SDK to work, and each ships as its own assembly and package.

| Package | NuGet ID | Models | Docs |
| --- | --- | --- | --- |
| navPlace | `IIIF.Manifest.Serializer.Net.NavPlace` | GeoJSON-shaped geolocation (`Point`/`LineString`/`Polygon`/`GeometryCollection`) attachable to `Collection`/`Manifest`/`Range`/`Canvas` | [./NavPlace/README.md](./NavPlace/README.md) |
| Georeference | `IIIF.Manifest.Serializer.Net.Georeference` | The Georeference extension's map-registration Annotation (`motivation: "georeferencing"`), pixel-space `resourceCoords`, and the two allowed transformation algorithms | [./Georeference/README.md](./Georeference/README.md) |
| Text Granularity | `IIIF.Manifest.Serializer.Net.TextGranularity` | The `page`/`block`/`paragraph`/`line`/`word`/`glyph` transcription-granularity vocabulary attachable to Annotations | [./TextGranularity/README.md](./TextGranularity/README.md) |
| Physical Dimensions | `IIIF.Manifest.Serializer.Net.PhysicalDimensions` | The real size of what a canvas shows, as a service of the canvas | [./PhysicalDimensions/README.md](./PhysicalDimensions/README.md) |
| Scale bar | `IIIF.Manifest.Serializer.Net.PhysicalDimensions.Viewer` | A plug-in for the viewers that shows the scale | [./PhysicalDimensions.Viewer/README.md](./PhysicalDimensions.Viewer/README.md) |
| Annotation overlay | `IIIF.Manifest.Serializer.Net.Annotations.Viewer` | A plug-in for the viewers that marks comments, tags, and transcriptions | [./Annotations.Viewer/README.md](./Annotations.Viewer/README.md) |
| Region links | `IIIF.Manifest.Serializer.Net.ContentState.Viewer` | A plug-in for the viewers to select a part of a page, and to create and open links to it | [./ContentState.Viewer/README.md](./ContentState.Viewer/README.md) |
| Annotation drawing | `IIIF.Manifest.Serializer.Net.Annotations.Editor` | A plug-in for the editors to draw rectangles and polygons, and to save them with a text as annotations | [./Annotations.Editor/README.md](./Annotations.Editor/README.md) |

All of them share the C# root namespace `IIIF.Manifests.Serializer.Extensions` (with `.ResourceCoords`
and `.Transformations` sub-namespaces inside the Georeference package) - the namespace does **not**
distinguish which physical package/assembly a type ships in. Each package's own README states this
explicitly and names the assembly in its Overview.

Georeference depends on navPlace (`ProjectReference` to
`IIIF.Manifest.Serializer.Net.NavPlace.csproj`) because its Annotation body reuses navPlace's
`NavPlace`/`Feature` FeatureCollection shape directly. navPlace and Text Granularity have no
dependency on each other or on Georeference. PhysicalDimensions depends on no other extension, and
PhysicalDimensions.Viewer on PhysicalDimensions and Viewer.Skia. Annotations.Viewer and ContentState.Viewer only depend on Viewer.Skia, and Annotations.Editor on
Editor.Core and Viewer.Skia. The first four depend on the core
`IIIF.Manifest.Serializer.Net` SDK project and on `Newtonsoft.Json`.

See [`../README.md`](../README.md) for the core SDK overview and
[`../SDK_VERSIONING_GUIDE.md`](../SDK_VERSIONING_GUIDE.md) for the milestone history behind these
extensions (Milestones 15-17 and Rounds 35, 38, 43, and 45 in particular).
