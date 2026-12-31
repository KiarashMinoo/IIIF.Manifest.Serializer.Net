using IIIF.Manifests.Serializer.Nodes;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     A chapter or section in a <see cref="TableOfContents" />.
/// </summary>
/// <param name="Range">The range, which has the label in all its languages, and any thumbnail or metadata.</param>
/// <param name="Target">
///     Where the entry leads: the range's start canvas, or else the first one in it. Null when the range has no
///     canvases.
/// </param>
/// <param name="Canvases">
///     All canvases of the entry and the ranges below it, in document order, e.g. to highlight the entry the user
///     is in.
/// </param>
/// <param name="Children">The entries below this one.</param>
public sealed record TableOfContentsEntry(
    Structure Range,
    CanvasTarget? Target,
    IReadOnlyList<CanvasTarget> Canvases,
    IReadOnlyList<TableOfContentsEntry> Children);
