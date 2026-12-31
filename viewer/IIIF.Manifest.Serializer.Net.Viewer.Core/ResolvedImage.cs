namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     An image that is ready to be drawn, or the reason why it can't be.
/// </summary>
/// <param name="Source">The image or its substitute; null if access is denied.</param>
/// <param name="Access">What the user may see; null if the image isn't protected at all.</param>
internal sealed record ResolvedImage(ImageTileSource? Source, ContentAccess? Access = null);
