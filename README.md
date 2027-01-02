# IIIF.Manifest.Serializer.Net

[![CI](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/actions/workflows/ci.yml/badge.svg)](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/actions/workflows/ci.yml)
[![SAST](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/actions/workflows/sast.yml/badge.svg)](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/actions/workflows/sast.yml)
[![Patch Management](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/actions/workflows/patch-management.yml/badge.svg)](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/actions/workflows/patch-management.yml)
[![NuGet](https://img.shields.io/nuget/v/IIIF.Manifest.Serializer.Net?logo=nuget)](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net)

[![License: MIT](https://img.shields.io/github/license/KiarashMinoo/IIIF.Manifest.Serializer.Net)](LICENSE)

[![Architecture diagram](https://gitdiagram.com/diagram-badge.svg)](https://gitdiagram.com/kiarashminoo/iiif.manifest.serializer.net?utm_source=readme&utm_medium=badge)

Version-aware .NET models and serializers for IIIF Presentation API resources, with support for legacy 2.x JSON and
modern Presentation API 3.0 output.

The core package targets `netstandard2.1`, uses `Newtonsoft.Json`, and exposes a fluent object model for building,
reading, converting, and serializing IIIF manifests, collections, canvases, annotation pages, annotations, content
resources, image services, and related IIIF service payloads.

## Status

- Package version: `Directory.Build.props` (all packages share it).
- Core target framework: `netstandard2.1`.
- Extension target framework: `netstandard2.1`.
- Test and example project target framework: `net10.0`.
- Checked-in coverage summary: about 82% line coverage (core + extension packages only).
- Test suite: 557 unit tests (xUnit + AwesomeAssertions) plus 8 architecture tests (NetArchTest.Rules), all passing.
- Documentation: every source folder under `src/`/`extensions/` now has a synchronized, source-derived
  API-reference README under `docs/` (see [Documentation](#documentation) below); it is
  current, not lagging.

## What It Supports

- IIIF Presentation API 2.0, 2.1, and 3.0 version-aware read/write paths.
- `Manifest`, `Collection`, `Canvas`, `Range`/`Structure`, `AnnotationPage`, `Annotation`, and standalone
  `AnnotationCollection`.
- Computed compatibility views for legacy 2.x shapes such as `sequences`, `images`, `otherContent`, `license`,
  `attribution`, `within`, and `description`.
- 3.0-native concepts such as `items`, `behavior`, `rights`, `requiredStatement`, `partOf`, `summary`, `provider`,
  `homepage`, `thumbnail`, `rendering`, `seeAlso`, `placeholderCanvas`, and `start`.
- W3C-style annotation bodies and targets, including `TextualBody`, `Choice`, multiple bodies, multiple targets,
  `SpecificResource`, and selectors.
- IIIF Image API service descriptors, including tiles, sizes, preferred/extra formats, extra qualities/features, and
  standalone `info.json` serialization.
- IIIF Auth 1.0 and Auth 2.0 service models, including Auth 2.0 probe/access/token/logout services and response
  payloads.
- IIIF Content Search 2.0 service and response models.
- IIIF Change Discovery 1.0 ordered collection/page and activity models.
- IIIF Content State 1.0 objects and `iiif-content` base64url encode/decode helpers.
- Opt-in, version-aware validation for manifests, collections, and manifest JSON.
- Recursive object-graph change tracking, including collection changes and manifest delta envelopes.
- Extension packages for navPlace, Georeference, Text Granularity, and Physical Dimensions, and a scale bar and an annotation overlay as plug-ins for the viewers.
- A UI-independent viewer package that turns Image API 2.x/3.0 services into zoom levels, tile grids, and image URLs,
  lays out canvases as pages, spreads, or a scroll, builds a table of contents from the ranges, and handles IIIF Auth
  1.0/2.0 sign-in for restricted images.
- A SkiaSharp rendering engine for viewers: pan, zoom, inertia, on-demand tile loading, and a tile cache.
- A WPF control that shows manifests, with mouse and keyboard input, data binding, and a sign-in window.
- A UI-independent editor package: finds annotations on a canvas, shares a selection between views, and has
  tree view models for the document and its ranges, undo and redo, a property inspector, and saving with validation.
- .NET MAUI controls for an editor: images and structure with one selection, and a toolbar, for phones and
  wide windows.
- WPF controls for an editor: tree, images, and properties side by side, a toolbar, and keyboard shortcuts.
- A .NET MAUI control for Android, iOS, macOS, and Windows, with touch input, data binding, and a sign-in page.
- An image server for ASP.NET Core: serves a folder of images by tiles, through the Image API 3.0 and 2.1.
- A cookbook example project with faithful C# reconstructions of 71 real IIIF Cookbook recipes.
- `System.Text.Json` interop for `Manifest`/`Collection`/`AnnotationCollection`/`ContentState`: each
  carries a bridging `[JsonConverter]` so `System.Text.Json.JsonSerializer.Serialize`/`Deserialize`
  (and ASP.NET Core's default (de)serialization) produce the same correct IIIF JSON as
  `IiifSerializer`, with no extra configuration.

## Standards Coverage

| Area                 | Current coverage                                                                                                                                                 |
|----------------------|------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Presentation API     | 2.0, 2.1, and 3.0 manifests and collections, plus 3.0 annotation collections.                                                                                    |
| W3C Annotation model | Annotation pages, annotation collections, multiple bodies, multiple targets, textual bodies, choices, specific resources, selectors, stylesheet, and `timeMode`. |
| Image API            | Embedded service descriptors, tiles, sizes, dimensions, preferred/extra formats, qualities, features, protocol, and standalone `info.json`.                      |
| Auth API             | Auth 1.0 service shape and Auth 2.0 probe/access/token/logout services plus response payloads.                                                                   |
| Content Search API   | Search/autocomplete services and response/result models.                                                                                                         |
| Change Discovery API | Ordered collections, ordered collection pages, activities, actors, targets, datasets, rights, and paging.                                                        |
| Content State API    | Content-state annotation objects, targets, point selectors, and `iiif-content` codec helpers.                                                                    |
| Extensions           | navPlace, Georeference, Text Granularity, and Physical Dimensions packages.                                                                                       |

## Projects

| Path                                                      | Purpose                                                                                                                                                              |
|-----------------------------------------------------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `src/IIIF.Manifest.Serializer.Net`                        | Core library and version-aware serializer.                                                                                                                           |
| `extensions/IIIF.Manifest.Serializer.Net.NavPlace`        | navPlace / GeoJSON-LD extension types.                                                                                                                               |
| `extensions/IIIF.Manifest.Serializer.Net.Georeference`    | Georeference annotation, target, selector, and transformation types.                                                                                                 |
| `extensions/IIIF.Manifest.Serializer.Net.TextGranularity` | Text Granularity extension values and helpers.                                                                                                                       |
| `extensions/IIIF.Manifest.Serializer.Net.PhysicalDimensions` | Physical Dimensions service: the real size of what a canvas shows. |
| `extensions/IIIF.Manifest.Serializer.Net.PhysicalDimensions.Viewer` | Scale bar for the viewers, as a plug-in. |
| `extensions/IIIF.Manifest.Serializer.Net.Annotations.Viewer` | Shows annotations in the viewers, as a plug-in. |
| `extensions/IIIF.Manifest.Serializer.Net.ContentState.Viewer` | Links to a part of a page for the viewers, as a plug-in. |
| `viewer/IIIF.Manifest.Serializer.Net.Viewer.Core`         | Tile sources, canvas paging, table of contents, and sign-in for viewers, without any UI dependency.                                                                                       |
| `viewer/IIIF.Manifest.Serializer.Net.Viewer.Skia`         | SkiaSharp rendering engine for viewers: pan/zoom, tile loading, and tile cache.                                                                                      |
| `viewer/IIIF.Manifest.Serializer.Net.Viewer.Wpf`          | WPF viewer control with paging, input, data binding, and sign-in through WebView2.                                                                                   |
| `viewer/IIIF.Manifest.Serializer.Net.Viewer.Maui`         | .NET MAUI viewer control with touch input, data binding, and sign-in through the browser of the platform.                                                            |
| `editor/IIIF.Manifest.Serializer.Net.Editor.Core`         | Hit testing, selection, tree view models, undo/redo, a property inspector, and saving for manifest editors, without any UI dependency.                               |
| `editor/IIIF.Manifest.Serializer.Net.Editor.Maui`         | .NET MAUI controls for manifest editors: canvas, tree, and properties with one selection, and a toolbar.                                                              |
| `editor/IIIF.Manifest.Serializer.Net.Editor.Wpf`          | WPF controls for manifest editors: tree, canvas, and properties side by side, a toolbar, and keyboard shortcuts.                                                     |
| `mcp/IIIF.Manifest.Serializer.Net.Mcp` | MCP server that lets AI assistants validate, convert, and compare manifests. |
| `server/IIIF.Manifest.Serializer.Net.ImageServer` | Serves the images of an ASP.NET Core application through the IIIF Image API 3.0 and 2.1. |
| `examples/IIIF.Manifest.Serializer.Net.Cookbook`          | IIIF Cookbook recipe builders.                                                                                                                                       |
| `examples/IIIF.Manifest.Serializer.Net.Examples`          | Smaller demo catalog.                                                                                                                                                |
| `examples/IIIF.Manifest.Serializer.Net.Viewer.Wpf.Demo`   | Small WPF viewer application (Windows only).                                                                                                                         |
| `examples/IIIF.Manifest.Serializer.Net.Viewer.Maui.Demo`  | Small .NET MAUI viewer application. It needs the MAUI workload, so it is not in the solution.                                                                        |
| `examples/IIIF.Manifest.Serializer.Net.Editor.Wpf.Demo`   | Small WPF editor application (Windows only).                                                                                                                         |
| `examples/IIIF.Manifest.Serializer.Net.Editor.Maui.Demo`  | Small .NET MAUI editor application. It needs the MAUI workload, so it is not in the solution.                                                                        |
| `examples/IIIF.Manifest.Serializer.Net.ImageServer.Demo` | Small web application that serves a folder of images and a manifest for them. |
| `tests/IIIF.Manifest.Serializer.Net.Tests`                | xUnit coverage for serializers, compatibility views, services, extensions, and examples.                                                                             |
| `tests/IIIF.Manifest.Serializer.Net.ArchTests`            | NetArchTest.Rules checks enforcing namespace layering (e.g. `Shared`/`Properties` must not depend on `Nodes`) and conventions (e.g. `Helpers` types must be static). |
| `tests/IIIF.Manifest.Serializer.Net.Viewer.Wpf.Tests`     | Tests of the WPF control. They need Windows, so the workflows only build them.                                                                                       |
| `tests/IIIF.Manifest.Serializer.Net.Viewer.Maui.Tests`    | Tests of the MAUI control. They run without a device, on any system.                                                                                                 |
| `tests/IIIF.Manifest.Serializer.Net.Editor.Maui.Tests`    | Tests of the MAUI editor controls, also without a device.                                                                                                            |
| `tests/IIIF.Manifest.Serializer.Net.Editor.Wpf.Tests`     | Tests of the WPF editor controls. They need Windows, so the workflows only build them.                                                                               |
| `docs/SDK_VERSIONING_GUIDE.md`                            | Detailed implementation and design history for the multi-version model.                                                                                              |
| `docs/SDK_FIRST_VERSION_IMPLEMENTATION_GUIDE.md`          | Target architecture and staged implementation plan for the first stable SDK version.                                                                                 |

## Architecture

`IiifSerializer` is a partial facade. The main `IiifSerializer.cs` file keeps the public `Serialize`/`Deserialize`
overloads and version dispatch, while resource-specific read/write logic lives in focused partial files:

- `IiifSerializer.Manifest.cs`
- `IiifSerializer.Collection.cs`
- `IiifSerializer.Canvas.cs`
- `IiifSerializer.Range.cs`
- `IiifSerializer.Annotation.cs`
- `IiifSerializer.AnnotationCollection.cs`
- `IiifSerializer.NodeExtras.cs`
- `IiifSerializer.Metadata.cs`
- `IiifSerializer.Provider.cs`
- `IiifSerializer.Service.cs`
- `IiifSerializer.ImageLikeResources.cs`
- `IiifSerializer.LinkResources.cs`
- `IiifSerializer.Helpers.cs`

The model uses fluent mutation methods backed by `TrackableObject<T>`. Additional/extension properties are bridged
through `JsonExtensionData`, allowing extension payloads such as navPlace, Georeference, and Text Granularity data to
survive JSON round trips.

## Quick Start

Install the core package:

```powershell
dotnet add package IIIF.Manifest.Serializer.Net
```

Install only the extension packages your application uses:

```powershell
dotnet add package IIIF.Manifest.Serializer.Net.NavPlace
dotnet add package IIIF.Manifest.Serializer.Net.Georeference
dotnet add package IIIF.Manifest.Serializer.Net.TextGranularity
dotnet add package IIIF.Manifest.Serializer.Net.PhysicalDimensions
dotnet add package IIIF.Manifest.Serializer.Net.PhysicalDimensions.Viewer
dotnet add package IIIF.Manifest.Serializer.Net.Annotations.Viewer
dotnet add package IIIF.Manifest.Serializer.Net.ContentState.Viewer
```

For a viewer that requests image tiles, add the viewer core package. To have them drawn as well, add the SkiaSharp
engine, which includes it. For a finished WPF or .NET MAUI control, add only
that one:

```powershell
dotnet add package IIIF.Manifest.Serializer.Net.Viewer.Core
dotnet add package IIIF.Manifest.Serializer.Net.Viewer.Skia
dotnet add package IIIF.Manifest.Serializer.Net.Viewer.Wpf
dotnet add package IIIF.Manifest.Serializer.Net.Viewer.Maui
```

To let users edit manifests, add one of the editor packages instead. The WPF and .NET MAUI ones include the viewer, and the core one is
for an editor with your own controls. The [editor guide](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Editor/README.md) has a first example for both:

```powershell
dotnet add package IIIF.Manifest.Serializer.Net.Editor.Core
dotnet add package IIIF.Manifest.Serializer.Net.Editor.Wpf
dotnet add package IIIF.Manifest.Serializer.Net.Editor.Maui
```

All 17 packages use the version in `Directory.Build.props`; the extension, viewer, and editor packages reference the
matching versions of the packages they need when packed.

```csharp
using IIIF.Manifests.Serializer;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.Services;

var manifest = new Manifest(
    "https://example.org/iiif/book/manifest",
    new Label("Example Manifest"));

var canvas = new Canvas(
    "https://example.org/iiif/book/canvas/p1",
    new Label("Page 1"),
    height: 1800,
    width: 1200);

var image = new ImageResource(
        "https://example.org/iiif/book/page1/full/max/0/default.jpg",
        "image/jpeg")
    .SetHeight(1800)
    .SetWidth(1200);

image.AddService(new Service(
    "http://iiif.io/api/image/3/context.json",
    "https://example.org/iiif/book/page1",
    "level1"));

canvas.AddAnnotation(new Annotation(
    "https://example.org/iiif/book/annotation/p1-image",
    image,
    canvas.Id));

manifest
    .AddItem(canvas)
    .SetRights(Rights.CcBy)
    .SetRequiredStatement(new RequiredStatement(
        new Label("Attribution"),
        new Description("Provided by Example Library")));

var v3Json = IiifSerializer.Serialize(manifest);

var v2Json = IiifSerializer.Serialize(
    manifest,
    new IiifSerializerOptions(IiifPresentationVersion.V2_1));

var parsed = IiifSerializer.DeserializeManifest(v3Json);
```

`IiifSerializerOptions.Default` writes Presentation API 3.0. Use `IiifPresentationVersion.V2_0` or
`IiifPresentationVersion.V2_1` when a legacy output shape is required.

## Version-Aware Model

The library stores most resources in a 3.0-shaped model and exposes legacy 2.x properties as compatibility views. For
example:

- `Manifest.Items` is the preferred canvas ordering; `Manifest.Sequences` is a computed legacy view.
- `Canvas.Items` holds `AnnotationPage`/`Annotation`; `Canvas.Images`, `Audios`, and `Videos` are computed legacy views.
- `Rights`, `RequiredStatement`, `PartOf`, and `Summary` are preferred; `License`, `Attribution`, `Within`, and
  `Description` remain readable legacy views.
- Legacy mutation APIs still work. They cause a compiler warning that names the 3.0 replacement.

This lets callers read old manifests, work with the current model, and write either 2.x or 3.0 JSON.

## Serializer Entry Points

```csharp
IiifSerializer.Serialize(manifest);
IiifSerializer.Serialize(manifest, new IiifSerializerOptions(IiifPresentationVersion.V2_1));
IiifSerializer.DeserializeManifest(json);

IiifSerializer.Serialize(collection);
IiifSerializer.DeserializeCollection(json);

IiifSerializer.Serialize(annotationCollection);
IiifSerializer.DeserializeAnnotationCollection(json);
```

Version detection is handled by `IiifPresentationVersionDetector` using context, type, and structural cues.

Alternatively, since `Manifest`/`Collection`/`AnnotationCollection`/`ContentState` each carry a
bridging `System.Text.Json` converter, plain `System.Text.Json.JsonSerializer` works too and
produces identical output - no `IiifSerializer` call, no converter registration required:

```csharp
using System.Text.Json;

string json = JsonSerializer.Serialize(manifest);           // same JSON as IiifSerializer.Serialize(manifest)
var parsed = JsonSerializer.Deserialize<Manifest>(json)!;    // version auto-detected, same as DeserializeManifest
```

## Annotation and Resource Modeling

The current annotation model covers the common Presentation 3.0/W3C Annotation shapes:

- `Annotation.Body` for a single body and `Annotation.Bodies` for sibling bodies.
- `Annotation.Target` for a single target and `Annotation.Targets` for multi-target annotations.
- `AnnotationTarget` for bare URI targets, typed resource references, and SpecificResource selectors.
- `TextualBody` for inline text, `Choice` for mutually exclusive alternatives, and `SpecificResource` for selected or
  styled sources.
- Selectors: `FragmentSelector`, `PointSelector`, `ImageApiSelector`, and `SvgSelector`.
- `BaseResourceJsonConverter` for polymorphic body dispatch across image, audio, video, textual, embedded, choice,
  specific-resource, and registered extension resource types.

## Extensions

The extension projects add spec-specific types and fluent helpers:

- navPlace: `NavPlace`, `Feature`, `Geometry`, geometry collections, coordinates, and `SetNavPlace`.
- Georeference: georeferencing annotations, SVG selectors, targets, resource coordinates, and
  polynomial/thin-plate-spline transformations.
- Text Granularity: `page`, `block`, `paragraph`, `line`, `word`, and `glyph`.
- Physical Dimensions: `PhysicalDimensions`, `PhysicalSize`, and `SetPhysicalDimensions` for canvases, and a `ScaleBar` for the viewers.
- Annotations in the viewers: `AnnotationOverlay` marks comments, tags, and transcriptions, and `GetText` tells what they say.

All extension projects target `netstandard2.1` and reference the core package. The core package and the viewers never reference them.

## Cookbook Examples

The cookbook project is organized into recipe-set classes:

- `FoundationRecipes`
- `CanvasAndStructureRecipes`
- `CollectionAndChoiceRecipes`
- `MediaVariationRecipes`
- `LinkingAndOperaRecipes`
- `DescriptivePropertiesRecipes`
- `ProviderAndTaggingRecipes`
- `AnnotationCollectionRecipes`
- `AdvancedCompositionRecipes`

`CookbookCatalog.GetAll()` returns the complete catalog as `ExampleDefinition` entries. Tests round-trip manifest and
collection examples through both 2.1 and 3.0 serializer paths.

The catalog excludes cookbook folders that do not contain manifest JSON of their own. The implemented recipe sets are
intended to exercise the serializer surface, not just provide snippets.

## Demo Catalog

`examples/IIIF.Manifest.Serializer.Net.Examples` contains a smaller `DemoCatalog` with examples for:

- Search and access services.
- Deep zoom image services.
- Paged books.
- Collection browsing.
- Legacy annotation list serialization.
- Map/navPlace data.

## Build and Test

The repository uses the .NET SDK configured by `global.json`:

```powershell
dotnet restore IIIF.Manifest.Serializer.Net.slnx
dotnet build IIIF.Manifest.Serializer.Net.slnx
dotnet test tests/IIIF.Manifest.Serializer.Net.Tests/IIIF.Manifest.Serializer.Net.Tests.csproj
dotnet test tests/IIIF.Manifest.Serializer.Net.ArchTests/IIIF.Manifest.Serializer.Net.ArchTests.csproj
```

Run the cookbook examples:

```powershell
dotnet run --project examples/IIIF.Manifest.Serializer.Net.Cookbook/IIIF.Manifest.Serializer.Net.Cookbook.csproj
```

Collect coverage:

```powershell
dotnet test tests/IIIF.Manifest.Serializer.Net.Tests/IIIF.Manifest.Serializer.Net.Tests.csproj `
  --collect:"XPlat Code Coverage" `
  --settings tests/IIIF.Manifest.Serializer.Net.Tests/coverlet.runsettings `
  --results-directory ./coverage-raw
```

The checked-in coverage summary currently reports line coverage around 82% (core and extension
packages only - demo/test harness assemblies are excluded, see
`tests/IIIF.Manifest.Serializer.Net.Tests/coverlet.runsettings`).

## Packaging

The package version is defined in `Directory.Build.props`. The core package metadata
describes the package as:

> Version-aware IIIF Presentation API manifest serializer using Newtonsoft.Json.

| Package | NuGet | Documentation |
| --- | --- | --- |
| `IIIF.Manifest.Serializer.Net` | [Core package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net) | [Project guide](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/README.md) |
| `IIIF.Manifest.Serializer.Net.NavPlace` | [navPlace package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.NavPlace) | [navPlace API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/NavPlace/README.md) |
| `IIIF.Manifest.Serializer.Net.Georeference` | [Georeference package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.Georeference) | [Georeference API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/Georeference/README.md) |
| `IIIF.Manifest.Serializer.Net.TextGranularity` | [Text Granularity package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.TextGranularity) | [Text Granularity API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/TextGranularity/README.md) |
| `IIIF.Manifest.Serializer.Net.PhysicalDimensions` | [Physical Dimensions package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.PhysicalDimensions) | [Physical Dimensions API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/PhysicalDimensions/README.md) |
| `IIIF.Manifest.Serializer.Net.PhysicalDimensions.Viewer` | [Scale bar package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.PhysicalDimensions.Viewer) | [Scale bar API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/PhysicalDimensions.Viewer/README.md) |
| `IIIF.Manifest.Serializer.Net.Annotations.Viewer` | [Annotation overlay package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.Annotations.Viewer) | [Annotation overlay API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/Annotations.Viewer/README.md) |
| `IIIF.Manifest.Serializer.Net.ContentState.Viewer` | [Region link package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.ContentState.Viewer) | [Region link API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/ContentState.Viewer/README.md) |
| `IIIF.Manifest.Serializer.Net.Viewer.Core` | [Viewer core package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.Viewer.Core) | [Viewer core API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Viewer/Core/README.md) |
| `IIIF.Manifest.Serializer.Net.Viewer.Skia` | [Viewer Skia package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.Viewer.Skia) | [Viewer Skia API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Viewer/Skia/README.md) |
| `IIIF.Manifest.Serializer.Net.Viewer.Wpf` | [Viewer WPF package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.Viewer.Wpf) | [Viewer WPF API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Viewer/Wpf/README.md) |
| `IIIF.Manifest.Serializer.Net.Viewer.Maui` | [Viewer MAUI package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.Viewer.Maui) | [Viewer MAUI API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Viewer/Maui/README.md) |
| `IIIF.Manifest.Serializer.Net.Editor.Core` | [Editor core package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.Editor.Core) | [Editor core API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Editor/Core/README.md) |
| `IIIF.Manifest.Serializer.Net.Editor.Wpf` | [Editor WPF package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.Editor.Wpf) | [Editor WPF API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Editor/Wpf/README.md) |
| `IIIF.Manifest.Serializer.Net.Editor.Maui` | [Editor MAUI package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.Editor.Maui) | [Editor MAUI API](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Editor/Maui/README.md) |
| `IIIF.Manifest.Serializer.Net.Mcp` | [MCP server package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.Mcp) | [MCP server guide](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Mcp/README.md) |
| `IIIF.Manifest.Serializer.Net.ImageServer` | [Image server package](https://www.nuget.org/packages/IIIF.Manifest.Serializer.Net.ImageServer) | [Image server guide](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/ImageServer/README.md) |

All 17 packages are consumed straight from [nuget.org](https://www.nuget.org) - there is no
`NuGet.Config` in this repository and no private/custom feed to configure.

This repository's package version is managed by the root `Directory.Build.props`. Folder-scoped
`Directory.Packages.props` files manage third-party dependency versions.

See the [release hygiene guide](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/README.md#release-hygiene) for how CI, SAST, patch
management, and NuGet publishing fit together, and the exact commands to smoke-test a release
locally before tagging.

## Documentation

- **[Project guide](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/README.md)** - installation, quick start,
  multi-version serialization, Newtonsoft.Json/System.Text.Json interop, the object model, the
  `IiifSerializer` architecture, services, extension packages, the Cookbook's Strategy+Registry
  design, and testing.
- **[Versioning and architecture guide](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/SDK_VERSIONING_GUIDE.md)** - the authoritative design
  record: the 2.x↔3.0 property mapping table, the Obsolete-tagging convention, and the full
  milestone history (multi-version reshape, extended standards coverage, the Cookbook catalog, the
  Facade/Strategy/Registry structural refactor, and the System.Text.Json interop bridge).
- **[Change tracking guide](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/CHANGE_TRACKING.md)** - the
  pull-based, EF Core-style object-graph change tracker: `HasChanges`/`GetChanges()`/`ClearChanges()`/
  `AcceptChanges()`, parent/child propagation, collection add/remove semantics, and changed-only
  manifest/delta output via `Manifest.GetChangedManifest()`/`GetChangeSet()`.
- **API reference** - every folder under `src/IIIF.Manifest.Serializer.Net/` and
  `extensions/*`, plus `viewer/*` and `editor/*`, has its own README under `docs/`, mirroring the source tree 1:1 (types, members,
  attributes, Mermaid diagrams, package dependencies). Two-level catalog below; each area links to
  its own deeper nesting.

  | Area | Types | Files | Diagrams |
    | --- | --- | --- | --- |
  | [Attributes](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Attributes/README.md) | 10 | 10 | ✓ |
  | [Change tracking](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/ChangeTracking/README.md) | 4 | 4 | ✓ |
  | [Extensions](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/README.md) | 30 | 33 | ✓ |
  | &nbsp;&nbsp;[NavPlace](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/NavPlace/README.md) | 9 | 10 | ✓ |
  | &nbsp;&nbsp;[Georeference](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/Georeference/README.md) | 11 | 11 | ✓ |
  | &nbsp;&nbsp;[TextGranularity](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/TextGranularity/README.md) | 2 | 2 | ✓ |
  | &nbsp;&nbsp;[PhysicalDimensions](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/PhysicalDimensions/README.md) | 4 | 4 | ✓ |
  | &nbsp;&nbsp;[PhysicalDimensions.Viewer](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/PhysicalDimensions.Viewer/README.md) | 2 | 2 | ✓ |
  | &nbsp;&nbsp;[Annotations.Viewer](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/Annotations.Viewer/README.md) | 2 | 4 | ✓ |
  | &nbsp;&nbsp;[ContentState.Viewer](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Extensions/ContentState.Viewer/README.md) | 4 | 4 | ✓ |
  | [Helpers](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Helpers/README.md) | 6 | 6 | ✓ |
  | [Nodes](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Nodes/README.md) | 34 | 34 | ✓ |
  | [Properties](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Properties/README.md) | 65 | 65 | ✓ |
  | [Shared](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Shared/README.md) | 39 | 36 | ✓ |
  | [System.Text.Json interop](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/SystemTextJson/README.md) | 4 | 4 | ✓ |
  | [Mcp](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Mcp/README.md) (a program, no API) | – | – | ✓ |
  | [ImageServer](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/ImageServer/README.md) | 4 | 12 | ✓ |
  | [Validation](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Validation/README.md) | 5 | 6 | ✓ |
  | [Viewer](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Viewer/README.md) (index, first example) | – | – | ✗ |
  | [Viewer.Core](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Viewer/Core/README.md) | 55 | 54 | ✓ |
  | [Viewer.Skia](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Viewer/Skia/README.md) | 12 | 11 | ✓ |
  | [Viewer.Wpf](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Viewer/Wpf/README.md) | 8 | 10 | ✓ |
  | [Viewer.Maui](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Viewer/Maui/README.md) | 21 | 27 | ✓ |
  | [Editor](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Editor/README.md) (index, first example) | – | – | ✗ |
  | [Editor.Core](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Editor/Core/README.md) | 21 | 27 | ✓ |
  | [Editor.Maui](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Editor/Maui/README.md) | 13 | 14 | ✓ |
  | [Editor.Wpf](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/Editor/Wpf/README.md) | 15 | 15 | ✓ |

  More than 200 public API types across 293 source files are documented in 56 source folders. See
  the [documentation catalog](https://github.com/KiarashMinoo/IIIF.Manifest.Serializer.Net/blob/main/docs/README.md#docs-catalog) for the fully expanded catalog
  (every subfolder, not just each area's direct children) and the coverage audit.

When changing serializer behavior, update tests and prefer checking the real JSON shape through `IiifSerializer` rather
than relying on direct `JsonConvert` output. Direct `JsonConvert` is still used for legacy compatibility surfaces and
for specific standalone payloads, but the version-aware serializer is the intended public entry point for manifests,
collections, and annotation collections. When adding a genuinely new 3.0-native property, back any legacy 2.x equivalent
with a computed read-only view rather than the other way around (see `docs/SDK_VERSIONING_GUIDE.md` §3-4).

## Author

Built by [Ahmad Kiarash Minoo](https://kiarashminoo.com/). Read the [IIIF.Manifest.Serializer.Net overview](https://kiarashminoo.com/projects/iiif-manifest-serializer-net/).

## License

See [LICENSE](LICENSE).
