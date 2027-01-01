using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Shared;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Pages through the canvases of a manifest: which canvases are shown together, how they are arranged, and
///     which one is current. The layout is computed once; after changes to the manifest, create a new navigator. Not
///     thread-safe: use it from the UI thread.
/// </summary>
public sealed class CanvasNavigator
{
    private readonly Dictionary<string, int> _indicesById = [];
    private readonly int[] _viewIndices;

    /// <summary>Creates a navigator positioned at the manifest's start canvas, or else at the first page.</summary>
    /// <param name="manifest">The manifest to page through.</param>
    /// <param name="range">
    ///     Shows only the canvases of this range, in its order and with its behavior and viewing direction where it
    ///     has them. By default, the first range with the behavior <c>sequence</c> is used if there is one, and all
    ///     canvases in document order otherwise.
    /// </param>
    /// <param name="layoutMode">
    ///     Overrides the mode the manifest asks for, e.g. to show single pages on a narrow screen.
    /// </param>
    public CanvasNavigator(Manifest manifest, Structure? range = null, CanvasLayoutMode? layoutMode = null)
    {
        if (manifest is null) throw new ArgumentNullException(nameof(manifest));

        var allCanvases = manifest.Items.OfType<Canvas>().ToList();
        var canvases = allCanvases;
        if ((range ?? manifest.Structures.FirstOrDefault(x => x.HasBehavior("sequence"))) is { } order)
        {
            canvases = FindCanvases(manifest, allCanvases, order);
            // A default order that is only a reference to an external range can't be followed.
            if (canvases.Count > 0 || range is not null) range = order;
            else canvases = allCanvases;
        }

        Canvases = canvases.AsReadOnly();
        for (var i = 0; i < canvases.Count; i++) _indicesById.TryAdd(canvases[i].Id, i);

        LayoutMode = layoutMode ?? (range is null ? null : GetLayoutMode(range)) ?? GetLayoutMode(manifest) ?? CanvasLayoutMode.Individuals;
        ViewingDirection = range?.ViewingDirection ?? manifest.ViewingDirection ?? ViewingDirection.Ltr;
        Views = new CanvasViewBuilder(Canvases, ViewingDirection).Build(LayoutMode);

        _viewIndices = new int[canvases.Count];
        for (var i = 0; i < Views.Count; i++)
            foreach (var placement in Views[i].Canvases)
                _viewIndices[placement.Index] = i;

        CurrentIndex = FindIndex(range?.StartCanvas) ?? FindIndex(manifest.Start?.SourceId) ?? FindIndexInPageOrder(0, 1) ?? -1;
    }

    /// <summary>Raised when <see cref="CurrentIndex" /> has changed.</summary>
    public event EventHandler? CurrentChanged;

    /// <summary>How the canvases are presented.</summary>
    public CanvasLayoutMode LayoutMode { get; }

    /// <summary>Direction in which the canvases follow each other; left to right by default.</summary>
    public ViewingDirection ViewingDirection { get; }

    /// <summary>All canvases in reading order.</summary>
    public IReadOnlyList<Canvas> Canvases { get; }

    /// <summary>
    ///     The views in reading order: one per canvas or spread, or a single one that holds all canvases when
    ///     <see cref="LayoutMode" /> is <see cref="CanvasLayoutMode.Continuous" />.
    /// </summary>
    public IReadOnlyList<CanvasView> Views { get; }

    /// <summary>Position of the current canvas in <see cref="Canvases" />; -1 if there are no canvases.</summary>
    public int CurrentIndex { get; private set; }

    /// <summary>The view that contains the current canvas; null if there are no canvases.</summary>
    public CanvasView? CurrentView => CurrentIndex < 0 ? null : Views[_viewIndices[CurrentIndex]];

    /// <summary>The current canvas and its place in <see cref="CurrentView" />; null if there are no canvases.</summary>
    public CanvasPlacement? CurrentCanvas => CurrentIndex < 0 ? null : GetPlacement(CurrentIndex);

    /// <summary>Whether <see cref="GoToNext" /> has somewhere to go.</summary>
    public bool CanGoToNext => FindNeighbor(CurrentIndex, 1) is not null;

    /// <summary>Whether <see cref="GoToPrevious" /> has somewhere to go.</summary>
    public bool CanGoToPrevious => FindNeighbor(CurrentIndex, -1) is not null;

    /// <summary>
    ///     Goes to the next view, or, in a continuous layout, to the next canvas within the view.
    /// </summary>
    /// <returns>False if this is the end.</returns>
    public bool GoToNext()
    {
        return GoToNeighbor(1);
    }

    /// <summary>
    ///     Goes to the previous view, or, in a continuous layout, to the previous canvas within the view.
    /// </summary>
    /// <returns>False if this is the beginning.</returns>
    public bool GoToPrevious()
    {
        return GoToNeighbor(-1);
    }

    /// <summary>Goes to a canvas by its position in <see cref="Canvases" />.</summary>
    public void GoTo(int index)
    {
        if (index < 0 || index >= Canvases.Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (index == CurrentIndex) return;

        CurrentIndex = index;
        CurrentChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Goes to a canvas by its id. A fragment, such as <c>#xywh=0,0,100,100</c>, is ignored.</summary>
    /// <returns>False if the canvas isn't among <see cref="Canvases" />.</returns>
    public bool GoTo(string canvasId)
    {
        if (canvasId is null) throw new ArgumentNullException(nameof(canvasId));
        if (FindIndex(canvasId) is not { } index) return false;

        GoTo(index);
        return true;
    }

    /// <summary>
    ///     Returns the canvases the user is likely to see next: those of the neighboring views, or, in a continuous
    ///     layout, the neighboring canvases. Pass them to <see cref="CanvasImageLoader.Preload" />.
    /// </summary>
    /// <param name="distance">How many steps to look ahead and back.</param>
    public IReadOnlyList<CanvasPlacement> GetAdjacentCanvases(int distance = 1)
    {
        if (distance < 0) throw new ArgumentOutOfRangeException(nameof(distance));

        var ahead = Walk(1).Take(distance);
        var back = Walk(-1).Take(distance);
        return ahead.Concat(back)
            .SelectMany(x => LayoutMode == CanvasLayoutMode.Continuous ? [GetPlacement(x)] : Views[_viewIndices[x]].Canvases)
            .ToList().AsReadOnly();
    }

    private static CanvasLayoutMode? GetLayoutMode<TNode>(BaseNode<TNode> node) where TNode : BaseNode<TNode>
    {
        if (node.HasBehavior("paged")) return CanvasLayoutMode.Paged;
        if (node.HasBehavior("continuous")) return CanvasLayoutMode.Continuous;
        return node.HasBehavior("individuals") || node.HasBehavior("unordered") ? CanvasLayoutMode.Individuals : null;
    }

    private static List<Canvas> FindCanvases(Manifest manifest, IEnumerable<Canvas> allCanvases, Structure range)
    {
        var canvasesById = allCanvases.GroupBy(x => x.Id).ToDictionary(x => x.Key, x => x.First());
        return new RangeTree(manifest).GetCanvasReferences(range)
            .Select(x => canvasesById.GetValueOrDefault(CanvasGeometry.SplitFragment(x).Id))
            .OfType<Canvas>()
            .Distinct()
            .ToList();
    }

    private CanvasPlacement GetPlacement(int index)
    {
        return Views[_viewIndices[index]].Canvases.First(x => x.Index == index);
    }

    private int? FindIndex(string? canvasId)
    {
        return canvasId is not null && _indicesById.TryGetValue(CanvasGeometry.SplitFragment(canvasId).Id, out var index) ? index : null;
    }

    private bool GoToNeighbor(int direction)
    {
        if (FindNeighbor(CurrentIndex, direction) is not { } index) return false;

        GoTo(index);
        return true;
    }

    private IEnumerable<int> Walk(int direction)
    {
        for (var index = FindNeighbor(CurrentIndex, direction); index is not null; index = FindNeighbor(index.Value, direction)) yield return index.Value;
    }

    // Both directions lead to the first canvas of a view.
    private int? FindNeighbor(int index, int direction)
    {
        if (index < 0) return null;
        if (LayoutMode != CanvasLayoutMode.Continuous) return FindIndexInPageOrder(_viewIndices[index] + direction, direction);

        var neighbor = index + direction;
        return neighbor >= 0 && neighbor < Canvases.Count ? neighbor : null;
    }

    private int? FindIndexInPageOrder(int viewIndex, int direction)
    {
        while (viewIndex >= 0 && viewIndex < Views.Count && !Views[viewIndex].IsInPageOrder) viewIndex += direction;
        return viewIndex >= 0 && viewIndex < Views.Count ? Views[viewIndex].Canvases[0].Index : null;
    }
}
