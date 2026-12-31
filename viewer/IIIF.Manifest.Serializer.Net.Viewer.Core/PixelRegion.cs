namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     A rectangle in the pixel coordinates of the full-resolution image, origin at the top left.
/// </summary>
public readonly record struct PixelRegion(int X, int Y, int Width, int Height);
