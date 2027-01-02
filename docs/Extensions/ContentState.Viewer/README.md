# ContentState.Viewer

The `IIIF.Manifest.Serializer.Net.ContentState.Viewer` package lets the user select a part of a page in the viewers for WPF and .NET MAUI,
and gives the link to it as a [IIIF Content State](https://iiif.io/api/content-state/1.0/), the address of an image with only that part, and a
citation. It also reads such links. It is a plug-in: it depends on [Viewer.Skia](../../Viewer/Skia/README.md), and the viewers don't depend
on it. Source: `extensions/IIIF.Manifest.Serializer.Net.ContentState.Viewer`, namespace `IIIF.Manifests.Serializer.Extensions`.

## Contents

- [Usage](#usage)
- [Behavior](#behavior)
- [Types & Members](#types--members)
- [Diagrams](#diagrams)
- [See Also](#see-also)

## Usage

Let the user draw a rectangle:

```csharp
using IIIF.Manifests.Serializer.Extensions;

var selection = new RegionSelection();
viewer.Overlays.Add(selection);

selection.IsDrawing = true; // e.g. from a toggle button; dragging draws now instead of moving the page
selection.SelectedChanged += async (_, _) =>
{
    if (selection.Selected is not { } target) return; // removed by a click

    var link = ContentLink.Create(viewer.Manifest, target).ToUrl("https://viewer.example.org/");
    var citation = Citation.Create(viewer.Manifest, target, link).ToString();
    var images = await RegionImage.GetUrlsAsync(viewer.Manifest, target, new HttpImageInfoProvider(httpClient));
};
```

Open a link that was pasted, or that the application was started with:

```csharp
if (ContentLink.TryParse(text, out var link))
{
    var manifest = IiifSerializer.DeserializeManifest(await httpClient.GetStringAsync(link.ManifestId));
    viewer.Manifest = manifest;
    if (link.FindTarget(manifest) is { } target)
    {
        viewer.GoTo(target);
        selection.Selected = target;
        viewer.Overlays[viewer.Overlays.IndexOf(selection)] = selection; // draws it again
    }
}
```

`GoTo` zooms until the part fills the view, so its outline can be just outside. To see it, pass `GoTo` a slightly larger region, as
`examples/IIIF.Manifest.Serializer.Net.Viewer.Wpf.Demo` does. The demo shows both of the above.

[↑ Back to top](#contents)

## Behavior

- Dragging selects while `IsDrawing` is true, a click removes the selection, and the mouse wheel or two fingers still zoom. The
  selection stays on the page where the drag began, in whole canvas units.
- Links contain only the target, which the specification recommends because it is shorter. Any viewer with support for Content State can
  open them, if it can load the manifest: its `id` has to be its public address.
- `TryParse` accepts the address of a viewer with an `iiif-content` parameter, the value of that parameter, the JSON of a content state, and
  the address of a manifest. Of several targets, it uses the first one.
- A link without the address of a manifest isn't accepted, and neither are addresses other than `http` and `https`. Still, a link can come
  from anyone, so treat the document behind it like any other download. If you use `ContentLink` on a server, check that the address
  doesn't lead into your own network before loading it.
- `GetUrlsAsync` converts canvas units to pixels of the image. It loads `info.json` if the manifest doesn't contain the size of the image.
  Servers of level 0 can't cut images, so there is no address then.
- The citation has no words of its own, so it fits every language. It prefers the texts in the language of the user interface.

Not covered: links to a time in a recording, to a range, or to an annotation that has to be downloaded first.

[↑ Back to top](#contents)

## Types & Members

| Type | Kind | Summary | Key Members |
| --- | --- | --- | --- |
| `RegionSelection` | class | The overlay the user draws on. | `IsDrawing`, `Selected`, `SelectedChanged`, `Color`, `StrokeWidth` (2), `ShadeColor`, `Paint` |
| `ContentLink` | class | A link to a page or a part of it. | `Create`, `TryParse`, `ToUrl`, `Encode`, `FindTarget`, `ManifestId`, `Target` |
| `RegionImage` | static class | Addresses of images with only the part. | `GetUrlsAsync` |
| `Citation` | record | What to write below a quoted image. | `Create`, `ToString`, `Title`, `Page`, `Attribution`, `Rights`, `Link` |

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    User -->|drag| Viewer[IiifManifestViewer]
    Viewer -->|IInteractiveOverlay| RegionSelection
    RegionSelection -->|CanvasTarget| ContentLink
    RegionSelection -->|CanvasTarget| RegionImage
    RegionSelection -->|CanvasTarget| Citation
    ContentLink -->|ToUrl| Link[iiif-content link]
    Link -->|TryParse, FindTarget| GoTo[viewer.GoTo]
    RegionImage -->|Image API| Image[image address]
```

[↑ Back to top](#contents)

## See Also

- [../../Nodes/Contents/ContentState/README.md](../../Nodes/Contents/ContentState/README.md) - the content state itself
- [../../Viewer/Skia/README.md](../../Viewer/Skia/README.md) - `IInteractiveOverlay`, for overlays of your own that the user can drag on

[↑ Back to top](#contents)
