namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     A rectangle in content coordinates, e.g. those of a IIIF canvas, origin at the top left.
/// </summary>
public readonly record struct ContentRegion(double X, double Y, double Width, double Height);
