namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     A point in content coordinates, e.g. those of a IIIF canvas, origin at the top left.
/// </summary>
public readonly record struct ContentPoint(double X, double Y);
