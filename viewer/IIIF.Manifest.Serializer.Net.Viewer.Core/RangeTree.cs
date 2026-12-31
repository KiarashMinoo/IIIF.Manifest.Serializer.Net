using IIIF.Manifests.Serializer.Nodes;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Resolves the links between ranges: 3.0 nests them, while 2.x lists all of them side by side and refers to
///     them by id.
/// </summary>
internal sealed class RangeTree
{
    private readonly Dictionary<string, Structure> _rangesById = [];

    public RangeTree(Manifest manifest)
    {
        foreach (var range in manifest.Structures) Register(range);

        var childIds = _rangesById.Values.SelectMany(GetChildIds).ToHashSet();
        Roots = manifest.Structures.Where(x => !childIds.Contains(x.Id)).ToList();
    }

    /// <summary>The ranges that aren't part of another range.</summary>
    public IReadOnlyList<Structure> Roots { get; }

    public IEnumerable<Structure> GetChildren(Structure range)
    {
        return range.Items.Select(Resolve).OfType<Structure>();
    }

    /// <summary>
    ///     Returns the canvas ids in a range and the ranges below it, possibly with a fragment, in document order.
    /// </summary>
    public IEnumerable<string> GetCanvasReferences(Structure range)
    {
        return GetCanvasReferences(range, []);
    }

    private IEnumerable<string> GetCanvasReferences(Structure range, HashSet<string> visited)
    {
        if (!visited.Add(range.Id)) yield break; // ranges that refer to each other in a circle

        foreach (var item in range.Items)
            if (item is CanvasReference or Canvas) yield return item.Id;
            else if (Resolve(item) is { } child)
                foreach (var reference in GetCanvasReferences(child, visited))
                    yield return reference;
    }

    private Structure? Resolve(object item)
    {
        return item switch
        {
            Structure range => range,
            RangeReference reference => _rangesById.GetValueOrDefault(reference.Id),
            _ => null
        };
    }

    private void Register(Structure range)
    {
        _rangesById.TryAdd(range.Id, range);
        foreach (var child in range.Items.OfType<Structure>()) Register(child);
    }

    private static IEnumerable<string> GetChildIds(Structure range)
    {
        return range.Items.Where(x => x is Structure or RangeReference).Select(x => x.Id);
    }
}
