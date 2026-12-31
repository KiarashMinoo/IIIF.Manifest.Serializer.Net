namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     The canvases that are shown together: a single canvas, two facing pages, or a whole scroll. Its content
///     coordinates start at the top left.
/// </summary>
public sealed class CanvasView
{
    internal CanvasView(IReadOnlyList<CanvasPlacement> canvases, bool isInPageOrder = true)
    {
        Canvases = canvases;
        IsInPageOrder = isInPageOrder;
        Width = canvases.Max(x => x.Bounds.X + x.Bounds.Width);
        Height = canvases.Max(x => x.Bounds.Y + x.Bounds.Height);
    }

    /// <summary>The canvases in reading order, which for right-to-left objects is not their order on screen.</summary>
    public IReadOnlyList<CanvasPlacement> Canvases { get; }

    /// <summary>Width of the content.</summary>
    public double Width { get; }

    /// <summary>Height of the content.</summary>
    public double Height { get; }

    /// <summary>
    ///     False for a <c>non-paged</c> canvas of a paged manifest, such as a foldout. Paging skips it, but it can
    ///     be opened with <see cref="CanvasNavigator.GoTo(int)" />, e.g. from the table of contents.
    /// </summary>
    public bool IsInPageOrder { get; }

    /// <summary>
    ///     Finds the canvases that are at least partly inside a region, e.g. the visible one, so that a long scroll
    ///     doesn't have to be loaded at once.
    /// </summary>
    public IReadOnlyList<CanvasPlacement> FindCanvases(ContentRegion region)
    {
        return Canvases.Where(x =>
                x.Bounds.X < region.X + region.Width && region.X < x.Bounds.X + x.Bounds.Width &&
                x.Bounds.Y < region.Y + region.Height && region.Y < x.Bounds.Y + x.Bounds.Height)
            .ToList().AsReadOnly();
    }
}
