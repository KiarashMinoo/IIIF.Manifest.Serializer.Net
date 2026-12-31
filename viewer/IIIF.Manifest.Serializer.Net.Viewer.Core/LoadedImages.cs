namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     The images of the canvases passed to <see cref="CanvasImageLoader.LoadAsync" />.
/// </summary>
/// <param name="Images">The images to draw, the first one at the bottom.</param>
/// <param name="Restricted">
///     The images the user can't see, or only in a lesser version, which is then among <paramref name="Images" />.
///     Always empty for a loader without a <see cref="ContentAuthenticator" />.
/// </param>
public sealed record LoadedImages(IReadOnlyList<PlacedImage> Images, IReadOnlyList<RestrictedImage> Restricted);
