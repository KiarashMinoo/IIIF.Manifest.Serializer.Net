# ImageServer

The `IIIF.Manifest.Serializer.Net.ImageServer` package serves the images of an ASP.NET Core application through the
[IIIF Image API](https://iiif.io/api/image/3.0/), versions 3.0 and 2.1 at level 2, so that viewers can zoom into them by tiles. It needs .NET 10,
and no other package of this SDK. Source: `server/IIIF.Manifest.Serializer.Net.ImageServer`.

## Contents

- [Usage](#usage)
- [Addresses](#addresses)
- [Options](#options)
- [Types](#types)
- [On the internet](#on-the-internet)
- [Behavior](#behavior)
- [Diagrams](#diagrams)
- [See Also](#see-also)

## Usage

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddIiifImageServer(options => options.Folder = "images");

var app = builder.Build();
app.MapIiifImages("/iiif");
app.Run();
```

`images/book/page1.jpg` is now at `/iiif/3/book%2Fpage1.jpg/info.json`, and any IIIF viewer can open this address.

A manifest needs the size of each image, which `IiifImageServer` knows. It comes from the service container:

```csharp
app.MapGet("/manifest.json", (IiifImageServer images) =>
{
    var size = images.GetSize("book/page1.jpg")!.Value;
    var imageId = "https://example.org/iiif/3/" + Uri.EscapeDataString("book/page1.jpg");
    var image = new ImageResource($"{imageId}/full/max/0/default.jpg", "image/jpeg").SetWidth(size.Width).SetHeight(size.Height)
        .AddService(new Service("http://iiif.io/api/image/3/context.json", imageId, "level2"));
    // ... add it to a canvas with an Annotation
});
```

`examples/IIIF.Manifest.Serializer.Net.ImageServer.Demo` is a complete application that serves a folder of images and a manifest for them:

```powershell
dotnet run --project examples/IIIF.Manifest.Serializer.Net.ImageServer.Demo -- C:\images
```

[↑ Back to top](#contents)

## Addresses

| Address | Answer |
| --- | --- |
| `{prefix}/3/{identifier}/info.json` | Size, tiles, and limits of the image, for Image API 3.0 |
| `{prefix}/3/{identifier}/{region}/{size}/{rotation}/{quality}.{format}` | The image, or a part of it |
| `{prefix}/3/{identifier}` | Redirects to `info.json` |
| `{prefix}/2/...` | The same for Image API 2.1 |

The identifier is the path inside the folder, including the extension, with `%2F` instead of `/`. Some proxies change `%2F` on the way; if yours does, keep
the images in one folder without subfolders.

| Parameter | Supported |
| --- | --- |
| region | `full`, `square`, `x,y,w,h`, `pct:x,y,w,h` |
| size | `max`, `w,`, `,h`, `pct:n`, `w,h`, `!w,h`. In 3.0 also with `^` to enlarge, and in 2.1 also `full` |
| rotation | `0`, `90`, `180`, `270`, and with `!` to mirror |
| quality | `default`, `color`, `gray`, `bitonal` |
| format | `jpg`, `png`, `webp` |

The files can be JPEG, PNG, or WebP (`.jpg`, `.jpeg`, `.png`, `.webp`).

[↑ Back to top](#contents)

## Options

| Option | Default | Effect |
| --- | --- | --- |
| `Folder` | | The folder with the images. A relative path starts at the content root of the application. |
| `Files` | | An `IFileProvider` instead of `Folder`, for example for embedded files. |
| `TileSize` | 512 | Width and height of the tiles in `info.json`. |
| `MaxSideLength` | 4096 | Longest side of an image that is sent. `max` is reduced to this, and larger sizes are refused. |
| `EncodingQuality` | 85 | Quality of JPEG and WebP, from 1 to 100. |
| `DecodedMemoryLimit` | 512 MB | Memory for decoded images. At 5 bytes per pixel, an image can have about 107 megapixels. |
| `TileMemoryLimit` | 128 MB | Memory for finished tiles; 0 turns this cache off. |
| `MaxConcurrentRequests` | number of processors | How many images are produced at the same time. |
| `MaxWaitingRequests` | 1000 | How many requests can wait. Further ones are answered with 503. |
| `CacheControl` | `private, max-age=3600` | How long browsers keep the answers. Use `public` for a CDN, if everybody may see the images. |

A wrong option stops the application when it starts.

[↑ Back to top](#contents)

## Types

| Type | Purpose |
| --- | --- |
| `ImageServerExtensions` | `AddIiifImageServer` and `MapIiifImages`, in the namespace `Microsoft.AspNetCore.Builder` |
| `ImageServerOptions` | The options above |
| `IiifImageServer` | `GetSize(identifier)`: the size of an image, or null if it can't be served |
| `ImageSize` | `Width` and `Height` in pixels |

[↑ Back to top](#contents)

## On the internet

- **Files**: only images inside the folder are served. `..`, hidden files, and other types are answered with 404. Links that you have put into the folder
  are followed.
- **Size**: the header of a file is read first, and an image that needs more than `DecodedMemoryLimit` is never decoded. Requests together stay within
  this limit as well, and wait if necessary. Progressive JPEG files need more memory than is counted, because the decoder keeps all of their data.
- **Repeated work**: requests for the same image share one decoded copy for about a minute, and finished tiles are kept in memory. A browser that
  already has an image gets a 304 without any work.
- **Too many requests**: the limits are for the whole server and not for each client. `MapIiifImages` returns a route group, so the rate limiter of
  ASP.NET Core can be added with `RequireRateLimiting`. Let it answer with 429, for which the viewers of this SDK wait.
- **Access**: images are public, unless you add `RequireAuthorization` to the route group. Browsers don't send cookies along when a viewer on another
  website loads an image, so this is for viewers on the same website. IIIF sign-in isn't offered.
- **Behind a proxy**: the addresses in `info.json` come from the request. Use the forwarded headers middleware of ASP.NET Core, or they start with `http` and
  the internal name. Set `AllowedHosts` as well.

[↑ Back to top](#contents)

## Behavior

- A replaced file is noticed at once, by its time and length. Browsers ask again when `CacheControl` has expired.
- Photos are turned as their Exif data says, and colors are converted to sRGB.
- JPEG files are faster than others when the whole image is shown, because they can be read in a reduced size. PNG and WebP are always read completely.
- Transparent parts are white in JPEG and stay transparent in PNG and WebP.
- Requests that ask for the same in different words share one cached image.
- Each tile blends with its neighbors, so no lines are visible between them.

Not supported: TIFF and JPEG 2000, rotation by other angles, images that stay on disk as finished tiles, and more properties in `info.json`, such as
`rights`.

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    Viewer -->|info.json| ImageInfoDocument
    Viewer -->|tile| ImageRequest
    ImageRequest --> IiifImageServer
    IiifImageServer -->|finished| Tiles[tile cache]
    IiifImageServer --> DecodedImageCache
    DecodedImageCache --> DecodedImage
    DecodedImage --> Files[folder]
    IiifImageServer --> ImageRenderer
```

[↑ Back to top](#contents)

## See Also

- [../Viewer/Core/README.md](../Viewer/Core/README.md) - the other side: requesting tiles from an image server
- [../Properties/Services/README.md](../Properties/Services/README.md) - `Service`, the image service in a manifest

[↑ Back to top](#contents)
