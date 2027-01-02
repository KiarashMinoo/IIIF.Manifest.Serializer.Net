# Viewer.Core

## Contents

- [Overview](#overview)
- [Usage](#usage)
- [Paging through canvases](#paging-through-canvases)
- [Table of contents](#table-of-contents)
- [Restricted content](#restricted-content)
- [Busy servers](#busy-servers)
- [How an image is requested](#how-an-image-is-requested)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [Package Dependencies](#package-dependencies)
- [See Also](#see-also)

## Overview

The `IIIF.Manifest.Serializer.Net.Viewer.Core` NuGet package holds the parts of a viewer that don't
depend on how it draws. It turns an Image API service into what has to be requested (pyramid levels, tiles,
and image URLs), arranges canvases into pages, spreads, or a scroll, builds the table of contents, and lets
users sign in to see restricted images. It supports Image API 2.0, 2.1, and 3.0, and doesn't draw or decode anything. Source: `viewer/IIIF.Manifest.Serializer.Net.Viewer.Core`,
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

    renderer.SetImages(images.Images);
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

## Restricted content

`ContentAuthenticator` handles IIIF Auth 1.0 and 2.0. Pass it to `CanvasImageLoader` instead of a
`TileSourceResolver`. Images the user may not see are then reported in `LoadedImages.Restricted`, together with
what the user can do about it.

```csharp
var cookies = new HttpClientHandler { CookieContainer = cookieContainer }; // filled by the host, see below
var authenticator = new ContentAuthenticator(new HttpClient(cookies), new MyAuthenticationHost(),
    new AuthenticationOptions { Origin = "https://viewer.example.org" });
var loader = new CanvasImageLoader(authenticator);
var renderer = new ImageRenderer(new HttpImageDataProvider(new HttpClient(new AccessTokenHandler(authenticator, cookies))));

// In ShowAsync:
var images = await loader.LoadAsync(view.Canvases);
renderer.SetImages(images.Images);
foreach (var restricted in images.Restricted)
    foreach (var prompt in restricted.Access.Prompts)
        AddButton(restricted.Bounds, prompt.Heading, prompt.Note, prompt.ConfirmLabel,
            onClick: async () => ShowError(await authenticator.SignInAsync(prompt)));

authenticator.AccessChanged += async (_, _) => await ShowAsync(); // after signing in or out
```

The application implements `IAuthenticationHost`, usually with a web view:

| Method | What it does |
| --- | --- |
| `OpenWindowAsync` | Shows a page (login, terms of use, logout) and completes when its window is closed. Copy the web view's cookies to the `CookieContainer` before returning. |
| `GetTokenMessageAsync` | Loads `request.Url` in a hidden `<iframe>` inside a page of the origin `AuthenticationOptions.Origin`, and returns the message it posts, as JSON. Check the sender's origin and `request.IsResponse(json)`. With Auth 1.0, a plain GET of `request.JsonUrl` with the user's cookies does the same. |

What happens for a restricted image:

1. Tokens at hand are tried, then the patterns that don't involve the user: `external`, then `kiosk`. One that
   fails isn't repeated for every image, but only after `AccessChanged`.
2. If that isn't enough, `Prompts` holds the rest: `clickthrough` before `login` (1.0), or `active` (2.0). `Heading` and
   `Note` of a prompt must be shown before signing in.
3. `SignInAsync` opens the page, waits until it is closed, and requests a token. The loader then checks the
   protected images again. Images that aren't protected are kept.

| `Access.Status` | Shown | Where it comes from |
| --- | --- | --- |
| `Granted` | The image. It isn't listed in `Restricted`. | 1.0: `info.json` is delivered. 2.0: the probe says 200, or 30x with a `location`, which is used instead. |
| `Reduced` | A lesser version. | 1.0: the server redirects to an `info.json` with another id. 2.0: the first `substitute` that is an image and accessible. |
| `Denied` | Nothing. | 1.0: 401 or 403. 2.0: any other status. |

**Tokens and cookies.** Servers protect the images themselves by cookies, so every `HttpClient` needs those. The token
is an extra:

- An Auth 2.0 token is only sent to the probe service. The specification forbids sending it anywhere else, so tile
  requests don't carry it.
- An Auth 1.0 token goes with `info.json` requests and, through `AccessTokenHandler`, with the tiles of images that
  were checked before. It is never sent to other domains. If an institution uses unrelated domains for its images and
  its login, allow that in `AuthenticationOptions.CanSendToken`.
- An expired token is renewed without the user while the server still accepts the cookie. Otherwise the prompts come
  back.
- When tiles that used to load fail with 401, the session on the server has ended. Call `Refresh()` to have the images
  checked again. Don't do that for every failed tile, but e.g. from a "Reload" button.

Other uses:

- `GetDocumentAsync(url)` loads a manifest or collection that may be restricted with Auth 1.0.
- `CheckAccessAsync(url, services)` checks any other resource, e.g. a video.
- `Sessions` and `SignOutAsync` are for a sign-out button. Remove the cookies from your own container as well.

Things to know:

- Texts from Auth 1.0 services may contain HTML. Don't insert them into a page unchecked.
- `Label.Language` tells translations apart; the application picks one.
- `IImageInfoProvider` isn't used together with an authenticator. To add caching, wrap the `HttpMessageHandler`.
- Without an authenticator, a restricted image fails to load like any other failed request.
- Not covered: choosing between several substitutes (the first is used; all are in `Access.Substitutes`), and
  probe services on a canvas or manifest, which `CanvasImageLoader` doesn't look at.

[↑ Back to top](#contents)

## Busy servers

When a server answers with 429 (Too Many Requests), `HttpImageInfoProvider`, `ContentAuthenticator`, and the
`HttpImageDataProvider` of [Viewer.Skia](../Skia/README.md) wait and ask again by themselves, through `BusyServerRetry`.

- The wait is 1 second at first and doubles each time, up to 1 minute. If `Retry-After` asks for more, that applies.
- Meanwhile, all requests to that server are held back. Then a single one tries whether it answers again.
- After 5 retries, the waiting requests fail. Later ones wait for the rest of the pause and try once.
- If `Retry-After` asks for more than 1 minute, requests to that server fail at once until the rest is shorter than that.

Each part has its own `BusyServerRetry` by default. Share one, so that a server that refuses tiles isn't asked for
`info.json` either. The connections that the WPF and MAUI controls create do that already.

```csharp
var retry = new BusyServerRetry(new BusyServerOptions { MaxRetries = 3 }); // 0 turns it off
var loader = new CanvasImageLoader(new TileSourceResolver(new HttpImageInfoProvider(httpClient, retry)));
var renderer = new ImageRenderer(new HttpImageDataProvider(httpClient, retry));
```

Your own `IImageInfoProvider` or `IImageDataProvider` can use `BusyServerRetry.SendAsync` too. Other errors, such as 503, aren't
retried.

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
- A failed `info.json` request throws from `ResolveAsync`. For restricted images, see
  [Restricted content](#restricted-content).
- Image API 1.x services throw `NotSupportedException`.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `ImageTileSource` | class | Pyramid, tiles, and renditions of one image. | `FromService`, `FromInfoJson`, `FromImageFile`, `Id`, `Size`, `Version`, `ComplianceLevel`, `IsTiled`, `Levels`, `Renditions`, `SelectLevel`, `SelectRendition`, `GetTile`, `GetTiles` |
| `TileSourceResolver` | class | Creates a tile source from an embedded service, fetching `info.json` if needed. | `ResolveAsync`, `RequiresInfoJson` |
| `IImageInfoProvider` | interface | Fetches `info.json`. | `GetInfoJsonAsync` |
| `HttpImageInfoProvider` | class | `IImageInfoProvider` over a caller-owned `HttpClient`. | `GetInfoJsonAsync` |
| `BusyServerRetry` | class | Waits for servers that answer with 429, and holds back other requests to them. | `SendAsync` |
| `BusyServerOptions` | record | How long and how often to wait. | `MaxRetries` (5), `FirstDelay` (1 s), `MaxDelay` (1 min) |
| `CanvasImageExtensions` | static class | Finds the images painted on a `Canvas`, looking inside `SpecificResource` and the default item of a `Choice`. | `GetPaintedImages` |
| `CanvasImage` | record | A painted image. | `Annotation`, `Resource`, `Service`, `Bounds` |
| `CanvasNavigator` | class | Groups canvases into views and keeps track of the current one. | `LayoutMode`, `ViewingDirection`, `Canvases`, `Views`, `CurrentIndex`, `CurrentView`, `CurrentCanvas`, `GoToNext`, `GoToPrevious`, `GoTo`, `CanGoToNext`, `CanGoToPrevious`, `GetAdjacentCanvases`, `CurrentChanged` |
| `CanvasLayoutMode` | enum | How canvases are presented. | `Individuals`, `Paged`, `Continuous` |
| `CanvasView` | class | The canvases shown together. | `Canvases`, `Width`, `Height`, `IsInPageOrder`, `FindCanvases` |
| `CanvasPlacement` | record | A canvas and its place in a view. | `Canvas`, `Index`, `Bounds`, `ToContent`, `ToCanvas` |
| `CanvasImageLoader` | class | Resolves and places the images of canvases, and keeps them. | `LoadAsync`, `Preload` |
| `LoadedImages` | record | What `LoadAsync` returns. | `Images`, `Restricted` |
| `RestrictedImage` | record | An image without full access. | `Canvas`, `Bounds`, `Access` |
| `ContentAuthenticator` | class | Checks access and lets the user sign in. | `CheckAccessAsync`, `GetDocumentAsync`, `SignInAsync`, `SignOutAsync`, `Refresh`, `Sessions`, `AccessChanged`, `Dispose` |
| `AuthenticationOptions` | record | Settings for signing in. | `Origin` (required), `TokenTimeout` (30 s), `RenewRejectedTokensAfter` (1 min), `CanSendToken` |
| `IAuthenticationHost` | interface | Browser windows, implemented by the application. | `OpenWindowAsync`, `GetTokenMessageAsync` |
| `AccessTokenRequest` | class | A request to a token service. | `Url`, `JsonUrl`, `MessageId`, `IsResponse` |
| `AccessTokenHandler` | class | `DelegatingHandler` that adds Auth 1.0 tokens to image requests. | |
| `ContentAccess` | record | Whether a resource can be shown, and what to do if not. | `Status`, `Prompts`, `Heading`, `Note`, `Substitutes`, `Location` |
| `AccessStatus` | enum | Extent of the access. | `Granted`, `Reduced`, `Denied` |
| `AccessPrompt` | record | A way to sign in, with its texts. | `Label`, `Heading`, `Note`, `ConfirmLabel` |
| `SignInResult` | record | Outcome of signing in. | `IsSignedIn`, `Error`, `Heading`, `Note` |
| `AuthenticationSession` | class | A service the user has access through. | `Label`, `LogoutLabel`, `HasLogoutPage` |
| `ProtectedDocument` | record | A document that may be restricted. | `Content`, `Access` |
| `PlacedImage` | record | An image and its place in the content. | `Source`, `Bounds` |
| `TableOfContents` | static class | Builds the navigation tree from the ranges. | `GetTableOfContents` |
| `TableOfContentsEntry` | record | A chapter or section. | `Range`, `Target`, `Canvases`, `Children` |
| `CanvasTarget` | record | A canvas, or a part of one. | `CanvasId`, `Region` |
| `ContentPoint` | record struct | A position in canvas or view coordinates. | `X`, `Y` |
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
`CanvasGeometry` (canvas sizes and `xywh` fragments), and `BehaviorExtensions`. For restricted content:
`AccessService` and `AccessPattern` (what Auth 1.0 and 2.0 services have in common), `AccessTokenStore` (sessions and
renewal), `AccessTokenResponse`, `TokenScope` (where 1.0 tokens may go), `RestrictedImageResolver` and `ResolvedImage`,
`WebAddress`, and `LenientJson`.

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

```mermaid
sequenceDiagram
    participant App
    participant Loader as CanvasImageLoader
    participant Auth as ContentAuthenticator
    participant Host as IAuthenticationHost
    participant Server
    App->>Loader: LoadAsync
    Loader->>Auth: check the image
    Auth->>Server: probe service (2.0) or info.json (1.0)
    Server-->>Auth: 401
    Loader-->>App: Restricted, with Prompts
    App->>Auth: SignInAsync(prompt)
    Auth->>Host: OpenWindowAsync, until closed
    Auth->>Host: GetTokenMessageAsync
    Host-->>Auth: token
    Auth-->>App: AccessChanged
    App->>Loader: LoadAsync
    Loader->>Auth: check the image
    Auth->>Server: probe service or info.json, with the token
    Server-->>Auth: 200
    Loader-->>App: Images
```

[↑ Back to top](#contents)

## Package Dependencies

`IIIF.Manifest.Serializer.Net`, at the same version. Nothing else.

[↑ Back to top](#contents)

## See Also

- [`Service`](../../Properties/Services/README.md) and [`Auth2`](../../Properties/Services/Auth2/README.md), the service
  descriptors this package reads
- [Viewer.Skia](../Skia/README.md), the rendering engine built on this package
- [Viewer.Wpf](../Wpf/README.md), a WPF control with an `IAuthenticationHost`
- [Viewer.Maui](../Maui/README.md), the same for .NET MAUI
- [SDK_VERSIONING_GUIDE.md, Rounds 20, 22, 23, and 42](../../SDK_VERSIONING_GUIDE.md) for the design decisions
