namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     The whole image at one particular size.
/// </summary>
/// <param name="Size">The pixel size of the rendition.</param>
/// <param name="Url">The Image API request URL.</param>
public sealed record ImageRendition(PixelSize Size, string Url);
