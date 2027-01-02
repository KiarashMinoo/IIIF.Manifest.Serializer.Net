# Viewer.Wpf

## Contents

- [Overview](#overview)
- [Usage](#usage)
- [Input](#input)
- [Toolbar](#toolbar)
- [Data binding](#data-binding)
- [Restricted images](#restricted-images)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [Tests](#tests)
- [Package Dependencies](#package-dependencies)
- [See Also](#see-also)

## Overview

The `IIIF.Manifest.Serializer.Net.Viewer.Wpf` NuGet package contains `IiifManifestViewer`, a WPF control that
shows a IIIF manifest. It connects the paging and sign-in of [Viewer.Core](../Core/README.md) and the drawing
engine of [Viewer.Skia](../Skia/README.md) to WPF input, data binding, and a WebView2 browser. The control only
displays manifests. Source: `viewer/IIIF.Manifest.Serializer.Net.Viewer.Wpf`, namespace
`IIIF.Manifests.Serializer.Viewer.Wpf`.

[↑ Back to top](#contents)

## Usage

The application has to target .NET 10 and Windows 10.0.19041 or later, since SkiaSharp's WPF package has no
assets for earlier versions:

```xml
<TargetFramework>net10.0-windows10.0.19041.0</TargetFramework>
<UseWPF>true</UseWPF>
```

```xml
<Window xmlns:iiif="clr-namespace:IIIF.Manifests.Serializer.Viewer.Wpf;assembly=IIIF.Manifest.Serializer.Net.Viewer.Wpf" ...>
    <iiif:IiifManifestViewer Background="#202020"
                             Manifest="{Binding Manifest}"
                             CurrentIndex="{Binding CurrentIndex}" />
</Window>
```

The application loads the manifest itself, e.g. with `IiifSerializer.DeserializeManifest`.
`examples/IIIF.Manifest.Serializer.Net.Viewer.Wpf.Demo` is a small viewer with a table of contents:

```powershell
dotnet run --project examples/IIIF.Manifest.Serializer.Net.Viewer.Wpf.Demo -- https://iiif.io/api/cookbook/recipe/0024-book-4-toc/manifest.json
```

[↑ Back to top](#contents)

## Input

| Input | Action |
| --- | --- |
| Mouse wheel | Zooms at the mouse position |
| Drag with the left button | Moves the content, which keeps gliding for a moment |
| Click | Raises `ContentClicked` with the canvases on screen and the position on them, unless it only stops gliding content |
| Arrow keys | Move the view |
| Page Down, Page Up | Next and previous page, pair of facing pages, or canvas of a scroll |
| +, − | Zoom at the center |
| 0 | Fits the page into the view |

The control has to have the keyboard focus for the keys. It takes the focus when it is clicked.

It also handles the WPF commands `NavigationCommands.NextPage`, `PreviousPage`, `IncreaseZoom`, and
`DecreaseZoom`, and its own `IiifManifestViewer.FitToViewCommand`. [`ViewerToolbar`](#toolbar) has buttons for all of them. Buttons of
your own need no code, and are disabled where there is no other page:

```xml
<Button Content="Next" Command="NavigationCommands.NextPage" CommandTarget="{Binding ElementName=Viewer}" />
```

There are no pinch gestures. [Viewer.Maui](../Maui/README.md) has them.

[↑ Back to top](#contents)

## Toolbar

`ViewerToolbar` is optional. It puts a bar above the viewer that is its content, and needs no commands or bindings:

```xml
<iiif:ViewerToolbar IsContentsVisible="True">
    <iiif:IiifManifestViewer Background="#202020" Manifest="{Binding Manifest}" CurrentIndex="{Binding CurrentIndex}" />
</iiif:ViewerToolbar>
```

- The buttons show or hide the table of contents, turn pages, zoom, and fit the whole page. Between the arrows is the page number.
- In a right-to-left book, the arrow for the next page is on the left.
- The table of contents opens beside the viewer, and the user can change its width. `IsContentsVisible` opens and closes it, and binds two-way by
  default. For manifests without one, the button is hidden.
- After changing the ranges of a manifest that is already shown, call `Refresh()` of the viewer. This also updates the table of contents.
- `Texts` translates the tooltips, which screen readers also read, and the format of the page number.
- Buttons that don't fit are in the overflow menu of the bar.

[↑ Back to top](#contents)

## Data binding

- `CurrentIndex` and `CurrentCanvas` bind two-way by default. Use either one; they always agree. In a
  continuous scroll they follow the scroll position.
- Values that don't exist in the manifest are ignored.
- A position that is set before the manifest is where the manifest opens. Replacing one manifest with another
  always starts where the new one wants to.
- The control doesn't notice changes inside a manifest that is already shown. Call `Refresh()` afterwards. It keeps the current canvas,
  the zoom, and the images that are still the same.
- `Highlights` outlines canvases or parts of them, in `HighlightColor`.
- `Overlays` draws your own or another package's `IViewerOverlay` above the images, e.g. the [scale bar](../../Extensions/PhysicalDimensions.Viewer/README.md)
  or the [annotations](../../Extensions/Annotations.Viewer/README.md).
- An overlay that implements `IInteractiveOverlay` gets the user's drags, e.g. to [select a part of a page](../../Extensions/ContentState.Viewer/README.md).
- `LocalImages` maps the addresses of images to files in memory, which are shown instead of downloading anything. Editors need this
  for images that aren't published yet.
- To open an entry of the table of contents, call `GoTo(entry.Target)`. This also zooms to the part of the canvas that
  the entry refers to.
- In a continuous scroll, the control only loads canvases that are visible.
- The control frees its images when it is unloaded, e.g. on a tab that isn't selected, and loads them again
  afterwards.

[↑ Back to top](#contents)

## Restricted images

By default, all viewers share a connection that can't sign in. For IIIF Auth 1.0 and 2.0, create a
`ViewerConnection` with sign-in and keep it as long as the application runs:

```csharp
// On the UI thread. Dispose it when the application closes.
public ViewerConnection Connection { get; } = ViewerConnection.CreateWithSignIn();
```

```xml
<iiif:IiifManifestViewer Connection="{Binding Connection}" Manifest="{Binding Manifest}" />
```

- The viewer then shows a bar with the server's text and a sign-in button below a restricted image. The button
  opens the login page in a window with a WebView2 browser, and the image appears once the user has signed in.
- The address in that window is visible but read-only, so users can check where they enter their password.
- Set `ShowMessages` to false to build your own bar from `RestrictedImages` and `LoadError`. `Texts` translates the
  few texts that don't come from the server.
- To load restricted manifests, use `Connection.Authenticator.GetDocumentAsync`.
- Users can stay signed in after a restart, because the browser keeps its cookies in `UserDataFolder`. Call
  `Connection.AuthenticationHost.ClearCookiesAsync` when another person takes over the computer.
- Servers see `https://iiif-viewer.example` as the origin of the application. Set
  `WebViewAuthenticationOptions.Origin` for an institution that only admits known origins.
- Signing in needs the WebView2 runtime. It is part of Windows 11; on Windows 10 the application may have to
  install it.

To use an `HttpClient` of your own, create the `WebViewAuthenticationHost` yourself, use its `Cookies` in every
handler, and pass the parts to the constructor of `ViewerConnection`.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `IiifManifestViewer` | control | Shows a manifest. | `Manifest`, `CurrentIndex`, `CurrentCanvas`, `CanvasCount`, `LayoutMode`, `Connection`, `ShowMessages`, `Texts`, `RestrictedImages`, `LoadError`, `Highlights`, `HighlightColor`, `LocalImages`, `Overlays`, `ContentClicked`, `GoToNext`, `GoToPrevious`, `GoTo`, `ZoomBy`, `FitToView`, `FitToViewCommand`, `Refresh`, `Retry` |
| `ViewerToolbar` | control | Buttons and the table of contents around a viewer. | `IsContentsVisible`, `Texts` |
| `ViewerToolbarTexts` | record | Texts of the toolbar. | `Contents`, `Previous`, `Next`, `Page`, `ZoomOut`, `ZoomIn`, `FitToView` |
| `ContentClickedEventArgs` | class | Where the user clicked. | `View`, `Point`, `Scale` |
| `ViewerConnection` | class | How images are loaded, and whether users can sign in. | `CreateWithSignIn`, `FromHttpClient`, `ImageLoader`, `DataProvider`, `Authenticator`, `AuthenticationHost`, `Dispose` |
| `ViewerTexts` | record | The control's own texts. | `SignIn`, `SignInFailed`, `Restricted`, `LoadFailed`, `Retry` |
| `WebViewAuthenticationHost` | class | `IAuthenticationHost` with a WebView2 browser. | `Origin`, `Cookies`, `OpenWindowAsync`, `GetTokenMessageAsync`, `ClearCookiesAsync`, `Dispose` |
| `WebViewAuthenticationOptions` | record | Settings of the browser. | `Origin`, `UserDataFolder`, `GetOwner` |

Internal: `TokenPage` (the hidden page that receives tokens) and `SignInWindow`. `BrowserCookies` (copies the browser's
cookies for `HttpClient`), `ContentsItem`, `LabelText`, `LocalImageProvider`, `PromptItem`, and `ViewContent` are in `viewer/Shared`, and their tests are with those of
[Viewer.Maui](../Maui/README.md), which run anywhere.

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    Input[Mouse, keyboard, commands] --> IiifManifestViewer
    ViewModel <-->|Manifest, CurrentIndex| IiifManifestViewer
    ViewerToolbar -->|commands, GoTo| IiifManifestViewer
    IiifManifestViewer --> CanvasNavigator
    IiifManifestViewer --> PanZoomController
    IiifManifestViewer --> ViewerConnection
    ViewerConnection -->|images| ImageRenderer
    PanZoomController -->|Viewport| ImageRenderer
    ImageRenderer --> SKElement
    ViewerConnection --> ContentAuthenticator
    ContentAuthenticator --> WebViewAuthenticationHost
    WebViewAuthenticationHost --> WebView2
```

[↑ Back to top](#contents)

## Tests

`tests/IIIF.Manifest.Serializer.Net.Viewer.Wpf.Tests` runs on Windows only, and needs the WebView2 runtime. It opens
real windows, and signs in to a local server with a real browser. The workflows run on Linux, where they build this
project but can't run it, so run it locally after changing the control:

```powershell
dotnet test tests/IIIF.Manifest.Serializer.Net.Viewer.Wpf.Tests
```

[↑ Back to top](#contents)

## Package Dependencies

- `IIIF.Manifest.Serializer.Net.Viewer.Skia`, at the same version
- [SkiaSharp.Views.WPF](https://www.nuget.org/packages/SkiaSharp.Views.WPF) (MIT)
- [Microsoft.Web.WebView2](https://www.nuget.org/packages/Microsoft.Web.WebView2) (BSD 3-Clause)

[↑ Back to top](#contents)

## See Also

- [Viewer.Core](../Core/README.md) for paging, the table of contents, and the sign-in flow
- [Viewer.Skia](../Skia/README.md) for zooming and tile loading
- [Viewer.Maui](../Maui/README.md) for the .NET MAUI control
- [Editor.Wpf](../../Editor/Wpf/README.md) for an editor around this control
- [SDK_VERSIONING_GUIDE.md, Rounds 24, 33, and 36](../../SDK_VERSIONING_GUIDE.md) for the design decisions
