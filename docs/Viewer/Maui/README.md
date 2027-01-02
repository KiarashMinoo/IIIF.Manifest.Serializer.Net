# Viewer.Maui

## Contents

- [Overview](#overview)
- [Usage](#usage)
- [Input](#input)
- [Toolbar](#toolbar)
- [Data binding](#data-binding)
- [Restricted images](#restricted-images)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [Building](#building)
- [Tests](#tests)
- [Package Dependencies](#package-dependencies)
- [See Also](#see-also)

## Overview

The `IIIF.Manifest.Serializer.Net.Viewer.Maui` NuGet package contains `IiifManifestViewer`, a .NET MAUI control that
shows a IIIF manifest on Android, iOS, macOS (Mac Catalyst), and Windows. It connects the paging and sign-in of
[Viewer.Core](../Core/README.md) and the drawing engine of [Viewer.Skia](../Skia/README.md) to touch input, data
binding, and the browser of the platform. Apart from input, it works like the [WPF control](../Wpf/README.md). The
control only displays manifests. Source: `viewer/IIIF.Manifest.Serializer.Net.Viewer.Maui`, namespace
`IIIF.Manifests.Serializer.Viewer.Maui`.

[↑ Back to top](#contents)

## Usage

The application needs .NET 10 and these versions of the platforms:

| Platform | Target framework | Oldest version it runs on |
| --- | --- | --- |
| Android | `net10.0-android` | 6.0 (API 23) |
| iOS, Mac Catalyst | `net10.0-ios`, `net10.0-maccatalyst` | 15.0 |
| Windows | `net10.0-windows10.0.19041.0` | 10.0.17763 |

Register the control in `MauiProgram`:

```csharp
builder.UseMauiApp<App>().UseIiifViewer();
```

```xml
<ContentPage xmlns:iiif="clr-namespace:IIIF.Manifests.Serializer.Viewer.Maui;assembly=IIIF.Manifest.Serializer.Net.Viewer.Maui" ...>
    <iiif:IiifManifestViewer BackgroundColor="#202020"
                             Manifest="{Binding Manifest}"
                             CurrentIndex="{Binding CurrentIndex}" />
</ContentPage>
```

The application loads the manifest itself, e.g. with `IiifSerializer.DeserializeManifest`. Android needs the `INTERNET`
permission. `examples/IIIF.Manifest.Serializer.Net.Viewer.Maui.Demo` is a small viewer. It needs the MAUI workload:

```powershell
dotnet workload install maui
dotnet run --project examples/IIIF.Manifest.Serializer.Net.Viewer.Maui.Demo -f net10.0-windows10.0.19041.0
```

[↑ Back to top](#contents)

## Input

| Input | Action |
| --- | --- |
| Two fingers | Zoom and move at the same time |
| Drag with one finger, a pen, or the left mouse button | Moves the content, which keeps gliding for a moment |
| Swipe with a finger or a pen | Turns the page |
| Tap near the edge | Turns the page |
| Tap or click | Raises `ContentTapped` |
| Mouse wheel | Zooms at the mouse position |

- A swipe only turns the page if there is nothing more to see in that direction. Otherwise it moves the content.
- Swipes and taps follow the viewing direction of the manifest. In a right-to-left book, the next page is on the left.
- Taps don't turn pages while the user is zoomed in.
- `ContentTapped` tells where the canvases were tapped. Set `Handled` to keep the tap from turning the page.
- In a continuous scroll, swipes only scroll, and taps near the edge go to the next or previous canvas.

There are no keyboard shortcuts. [`ViewerToolbar`](#toolbar) has buttons. For your own, the control has `NextCommand`, `PreviousCommand`,
`ZoomInCommand`, `ZoomOutCommand`, and `FitToViewCommand`. Those for paging are disabled where there is no other page:

```xml
<Button Text="Next" Command="{Binding NextCommand, Source={x:Reference Viewer}}" />
```

The control takes all touches, so it can't be scrolled as part of a `ScrollView`.

[↑ Back to top](#contents)

## Toolbar

`ViewerToolbar` is optional. It shows buttons around its viewer, and needs no commands or bindings:

```xml
<iiif:ViewerToolbar>
    <iiif:IiifManifestViewer BackgroundColor="#202020" Manifest="{Binding Manifest}" CurrentIndex="{Binding CurrentIndex}" />
</iiif:ViewerToolbar>
```

| Width | Buttons | Table of contents |
| --- | --- | --- |
| Below 600 | Float above the lower edge, without those for zooming | Covers the viewer until the user has chosen an entry |
| From 600 | In a bar above the viewer | Beside the viewer |

- The buttons show or hide the table of contents, turn pages, zoom, and fit the whole page. Between the arrows is the page number.
- In a right-to-left book, the arrow for the next page is on the left.
- `IsContentsVisible` opens and closes the table of contents, and binds two-way by default. For manifests without one, the button is hidden.
- After changing the ranges of a manifest that is already shown, call `Refresh()` of the viewer. This also updates the table of contents.
- `Texts` translates the tooltips, which screen readers also read, and the format of the page number.
- Messages and sign-in buttons of the viewer stay clear of the floating buttons.

[↑ Back to top](#contents)

## Data binding

- `CurrentIndex` and `CurrentCanvas` bind two-way by default. Use either one; they always agree. In a
  continuous scroll they follow the scroll position.
- Values that don't exist in the manifest are ignored.
- A position that is set before the manifest is where the manifest opens. Replacing one manifest with another
  always starts where the new one wants to.
- After changing a manifest that is already shown, call `Refresh()`. It keeps the current canvas, the zoom, and the images that are
  still the same. If the current canvas is gone, the viewer shows the one at its place.
- `LocalImages` holds image files by URL that the viewer shows instead of downloading them, e.g. before they are published.
- To open an entry of the table of contents, call `GoTo(entry.Target)`. This also zooms to the part of the canvas that
  the entry refers to.
- `Highlights` outlines canvases or parts of them, e.g. a selection, in the `HighlightColor`.
- `Overlays` draws your own or another package's `IViewerOverlay` above the images, e.g. the [scale bar](../../Extensions/PhysicalDimensions.Viewer/README.md)
  or the [annotations](../../Extensions/Annotations.Viewer/README.md).
- An overlay that implements `IInteractiveOverlay` gets the user's drags, e.g. to [select a part of a page](../../Extensions/ContentState.Viewer/README.md).
- In a continuous scroll, the control only loads canvases that are visible.
- The control frees its images when it is unloaded, e.g. because another page is shown, and loads them again afterwards.

[↑ Back to top](#contents)

## Restricted images

By default, all viewers share a connection that can't sign in. For IIIF Auth 1.0 and 2.0, create a
`ViewerConnection` with sign-in and keep it as long as the application runs:

```csharp
// On the UI thread.
public ViewerConnection Connection { get; } = ViewerConnection.CreateWithSignIn();
```

```xml
<iiif:IiifManifestViewer Connection="{Binding Connection}" Manifest="{Binding Manifest}" />
```

- The viewer then shows a bar with the server's text and a sign-in button below a restricted image. The button
  opens the login on a modal page with the browser of the platform, and the image appears once the user has signed in.
- The address on that page is visible but read-only, so users can check where they enter their password.
- The page opens in the first window of the application. Set `WebViewAuthenticationOptions.GetNavigation` for another one.
- Set `ShowMessages` to false to build your own bar from `RestrictedImages` and `LoadError`. `Texts` translates the
  few texts that don't come from the server, and `WebViewAuthenticationOptions.CloseText` the button on the login page.
- To load restricted manifests, use `Connection.Authenticator.GetDocumentAsync`.
- Users can stay signed in after a restart, because the browser keeps its cookies. Call
  `Connection.AuthenticationHost.ClearCookiesAsync` when another person takes over the device. On Android, iOS, and macOS
  this deletes the cookies of all web views in the application.
- Don't set `WebView.Cookies` on other web views of the application: MAUI then deletes the cookies it doesn't find
  there, and the user is signed out.
- Servers see `https://iiif-viewer.example` as the origin of the application. Set
  `WebViewAuthenticationOptions.Origin` for an institution that only admits known origins.
- On Windows, signing in needs the WebView2 runtime. It is part of Windows 11.

To use an `HttpClient` of your own, create the `WebViewAuthenticationHost` yourself, build every client on a handler
from its `CreateHandler`, and pass the parts to the constructor of `ViewerConnection`.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `AppBuilderExtensions` | static class | Registers the control. | `UseIiifViewer` |
| `IiifManifestViewer` | control | Shows a manifest. | `Manifest`, `CurrentIndex`, `CurrentCanvas`, `CanvasCount`, `LayoutMode`, `Connection`, `ShowMessages`, `Texts`, `RestrictedImages`, `LoadError`, `NextCommand`, `PreviousCommand`, `ZoomInCommand`, `ZoomOutCommand`, `FitToViewCommand`, `GoToNext`, `GoToPrevious`, `GoTo`, `ZoomBy`, `FitToView`, `Retry`, `Refresh`, `LocalImages`, `Overlays`, `Highlights`, `HighlightColor`, `MessageMargin`, `ContentTapped` |
| `ViewerToolbar` | control | Buttons and the table of contents around a viewer. | `Viewer`, `IsContentsVisible`, `Texts` |
| `ViewerToolbarTexts` | record | Texts of the toolbar. | `ShowContents`, `HideContents`, `Previous`, `Next`, `Page`, `ZoomOut`, `ZoomIn`, `FitToView` |
| `ContentTappedEventArgs` | class | A tap or click on the canvases. | `View`, `Point`, `Scale`, `Handled` |
| `ViewerConnection` | class | How images are loaded, and whether users can sign in. | `CreateWithSignIn`, `FromHttpClient`, `ImageLoader`, `DataProvider`, `Authenticator`, `AuthenticationHost`, `Dispose` |
| `ViewerTexts` | record | The control's own texts. | `SignIn`, `SignInFailed`, `Restricted`, `LoadFailed`, `Retry` |
| `WebViewAuthenticationHost` | class | `IAuthenticationHost` with the browser of the platform. | `Origin`, `CreateHandler`, `OpenWindowAsync`, `GetTokenMessageAsync`, `ClearCookiesAsync`, `Dispose` |
| `WebViewAuthenticationOptions` | record | Settings of the browser. | `Origin`, `UserDataFolder` (Windows), `GetNavigation`, `CloseText` |

Internal: `TouchInput` (fingers to panning, zooming, swipes, and taps), `IconButton` (also compiled by Editor.Maui), `MessageBar`, `SignInPage`, `IPlatformBrowser` with a
`PlatformBrowser` in each folder of `Platforms`, `TopLevelScripts`, `JavaScript`, `CookieHandler` (sends the browser's cookies with each
request), `ICookieJar`, and `ContainerCookieJar`. `viewer/Shared` holds the files that the WPF control compiles as well:
`BrowserCookies`, `ContentsItem`, `LabelText`, `LocalImageProvider`, `PromptItem`, and `ViewContent`.

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    Touch[Fingers, pen, mouse] --> TouchInput
    TouchInput --> PanZoomController
    TouchInput -->|swipe, tap| IiifManifestViewer
    ViewModel <-->|Manifest, CurrentIndex| IiifManifestViewer
    ViewerToolbar -->|commands, GoTo| IiifManifestViewer
    IiifManifestViewer --> CanvasNavigator
    IiifManifestViewer --> ViewerConnection
    ViewerConnection -->|images| ImageRenderer
    PanZoomController -->|Viewport| ImageRenderer
    ImageRenderer --> SKCanvasView
    ViewerConnection --> ContentAuthenticator
    ContentAuthenticator --> WebViewAuthenticationHost
    WebViewAuthenticationHost --> PlatformBrowser
    PlatformBrowser --> Native[WebView2, WKWebView, Android WebView]
```

[↑ Back to top](#contents)

## Building

The solution builds the control for plain .NET, and on a Windows computer also for Windows. Neither needs a workload.
`BuildMobile` adds Android, iOS, and macOS:

```powershell
dotnet workload install maui
dotnet build viewer/IIIF.Manifest.Serializer.Net.Viewer.Maui -p:BuildMobile=true
```

On Linux, this fails: there is no iOS workload, and the Windows App SDK has tools that only run on Windows. The release
therefore runs on Windows, the only system that builds all five libraries.

The library for plain .NET lets a class library or a test project use the control; it can't sign in.

[↑ Back to top](#contents)

## Tests

`tests/IIIF.Manifest.Serializer.Net.Viewer.Maui.Tests` runs on any system, without a device. It touches the control,
draws it to memory, and signs in to a local server with a simple stand-in for the browser:

```powershell
dotnet test tests/IIIF.Manifest.Serializer.Net.Viewer.Maui.Tests
```

The `PlatformBrowser` classes have no automated tests. Use the demo on a device after changing them.

[↑ Back to top](#contents)

## Package Dependencies

- `IIIF.Manifest.Serializer.Net.Viewer.Skia`, at the same version
- [SkiaSharp.Views.Maui.Controls](https://www.nuget.org/packages/SkiaSharp.Views.Maui.Controls) (MIT), which brings in
  .NET MAUI (MIT)

On Windows, MAUI itself depends on the Windows App SDK and Win2D, which come under Microsoft's own license terms. Every
MAUI application for Windows has them. They are the only exception to the license rule of this repository.

[↑ Back to top](#contents)

## See Also

- [Viewer.Core](../Core/README.md) for paging, the table of contents, and the sign-in flow
- [Viewer.Skia](../Skia/README.md) for zooming and tile loading
- [Viewer.Wpf](../Wpf/README.md) for the WPF control
- [SDK_VERSIONING_GUIDE.md, Rounds 25 and 36](../../SDK_VERSIONING_GUIDE.md) for the design decisions
