using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Groups canvases into views and arranges the canvases within each view.
/// </summary>
internal sealed class CanvasViewBuilder(IReadOnlyList<Canvas> canvases, ViewingDirection viewingDirection)
{
    private readonly bool _isVertical = viewingDirection.Value is "top-to-bottom" or "bottom-to-top";
    private readonly bool _isReversed = viewingDirection.Value is "right-to-left" or "bottom-to-top";

    public IReadOnlyList<CanvasView> Build(CanvasLayoutMode layoutMode)
    {
        if (canvases.Count == 0) return [];

        return layoutMode switch
        {
            CanvasLayoutMode.Paged => BuildPagedViews(),
            CanvasLayoutMode.Continuous => [CreateView(Enumerable.Range(0, canvases.Count).ToList())],
            _ => Enumerable.Range(0, canvases.Count).Select(x => CreateView([x])).ToList().AsReadOnly()
        };
    }

    private IReadOnlyList<CanvasView> BuildPagedViews()
    {
        var isPaged = canvases.Select(x => !x.HasBehavior("non-paged")).ToArray();
        if (!isPaged.Contains(true)) isPaged = isPaged.Select(_ => true).ToArray(); // otherwise paging would lead nowhere

        var groups = new List<List<int>>();
        List<int>? openSpread = null;
        for (var i = 0; i < canvases.Count; i++)
        {
            if (!isPaged[i])
            {
                // Doesn't interrupt the spread: a foldout can sit between its two pages.
                groups.Add([i]);
            }
            else if (canvases[i].HasBehavior("facing-pages"))
            {
                // Depicts both pages of an opening, so the next canvas is the back of a leaf again.
                groups.Add([i]);
                openSpread = null;
            }
            else if (openSpread is not null)
            {
                openSpread.Add(i);
                openSpread = null;
            }
            else
            {
                groups.Add([i]);
                // The first page is a recto, which has no facing page.
                if (isPaged.Take(i).Contains(true)) openSpread = groups[^1];
            }
        }

        return groups.Select(x => CreateView(x, isPaged[x[0]])).ToList().AsReadOnly();
    }

    private CanvasView CreateView(IReadOnlyList<int> indices, bool isInPageOrder = true)
    {
        // The units of different canvases are unrelated, so only making them equally long at the shared edge lines them up.
        var sizes = indices.Select(x => CanvasGeometry.GetSize(canvases[x])).ToList();
        var sharedLength = sizes.Max(x => _isVertical ? x.Width : x.Height);

        var placements = new CanvasPlacement[indices.Count];
        var position = 0d;
        for (var step = 0; step < indices.Count; step++)
        {
            var i = _isReversed ? indices.Count - 1 - step : step;
            var size = sizes[i];
            var length = _isVertical
                ? (double)size.Height * sharedLength / size.Width
                : (double)size.Width * sharedLength / size.Height;
            var bounds = _isVertical
                ? new ContentRegion(0, position, sharedLength, length)
                : new ContentRegion(position, 0, length, sharedLength);
            placements[i] = new CanvasPlacement(canvases[indices[i]], indices[i], bounds);
            position += length;
        }

        return new CanvasView(Array.AsReadOnly(placements), isInPageOrder);
    }
}
