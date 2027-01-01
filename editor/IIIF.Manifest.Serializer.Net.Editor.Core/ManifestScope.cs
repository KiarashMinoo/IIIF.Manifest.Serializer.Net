using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     Resolves ids within a manifest: canvases, and the ranges that 2.x lists side by side and links by id.
/// </summary>
internal sealed class ManifestScope
{
    private readonly Dictionary<string, Canvas> _canvases = [];
    private readonly Dictionary<string, Structure> _ranges = [];
    private readonly Dictionary<string, Structure> _definitions = [];
    private readonly HashSet<string> _linkedIds = [];

    public ManifestScope(Manifest manifest)
    {
        Manifest = manifest;
        foreach (var canvas in manifest.Items.OfType<Canvas>()) _canvases.TryAdd(canvas.Id, canvas);
        foreach (var range in manifest.Structures)
        {
            _definitions.TryAdd(range.Id, range);
            Register(range);
        }
    }

    public Manifest Manifest { get; }

    /// <summary>Whether ranges refer to other ranges by id, instead of containing them.</summary>
    public bool HasLinkedRanges => _linkedIds.Count > 0;

    /// <summary>All ranges, also those inside others.</summary>
    public IReadOnlyCollection<Structure> Ranges => _ranges.Values;

    public Canvas? FindCanvas(string id)
    {
        return _canvases.GetValueOrDefault(CanvasGeometry.SplitFragment(id).Id);
    }

    public Structure? FindRange(string id)
    {
        return _ranges.GetValueOrDefault(id);
    }

    /// <summary>Returns the range that references with this id stand for, unless it is already inside another range.</summary>
    public Structure? FindDefinition(string id)
    {
        return _definitions.GetValueOrDefault(id);
    }

    /// <summary>Whether another range refers to this one by id.</summary>
    public bool IsLinked(Structure range)
    {
        return _linkedIds.Contains(range.Id);
    }

    /// <summary>Returns a range and everything below it, each range once.</summary>
    public IEnumerable<Structure> GetRangeAndDescendants(Structure range, HashSet<Structure>? visited = null)
    {
        visited ??= [];
        if (!visited.Add(range)) yield break;

        yield return range;
        foreach (var item in range.Items)
            if ((item as Structure ?? (item is RangeReference ? FindRange(item.Id) : null)) is { } child)
                foreach (var descendant in GetRangeAndDescendants(child, visited))
                    yield return descendant;
    }

    private void Register(Structure range)
    {
        _ranges.TryAdd(range.Id, range);
        foreach (var item in range.Items)
            if (item is Structure child) Register(child);
            else if (item is RangeReference) _linkedIds.Add(item.Id);
    }
}
