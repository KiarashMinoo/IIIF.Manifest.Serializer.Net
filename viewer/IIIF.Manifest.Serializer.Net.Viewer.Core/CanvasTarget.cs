namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     A canvas, or a part of one, that a table of contents entry leads to.
/// </summary>
/// <param name="CanvasId">Id of the canvas, without a fragment. Pass it to <see cref="CanvasNavigator.GoTo(string)" />.</param>
/// <param name="Region">
///     The part of the canvas, in canvas coordinates, or null for all of it. To zoom to it, convert it with
///     <see cref="CanvasPlacement.ToContent" />.
/// </param>
public sealed record CanvasTarget(string CanvasId, ContentRegion? Region);
