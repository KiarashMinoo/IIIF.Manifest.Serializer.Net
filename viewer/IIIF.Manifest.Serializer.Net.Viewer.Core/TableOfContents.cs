using IIIF.Manifests.Serializer.Nodes;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Builds a navigation tree from the ranges of a manifest.
/// </summary>
public static class TableOfContents
{
    // "sequence" defines a page order, and "thumbnail-nav" is meant for a different kind of navigation.
    private static readonly string[] HiddenBehaviors = ["no-nav", "sequence", "thumbnail-nav"];

    /// <summary>
    ///     Returns the top entries of the table of contents; empty if the manifest has none. Ranges without a label
    ///     are left out and their children move up. Ranges that aren't meant for a table of contents are left out
    ///     along with everything below them.
    /// </summary>
    /// <remarks>
    ///     A single 2.x range with the viewing hint <c>top</c> only holds the table of contents together, so its
    ///     children are returned. Several of them are alternative structures, and are returned themselves.
    /// </remarks>
    public static IReadOnlyList<TableOfContentsEntry> GetTableOfContents(this Manifest manifest)
    {
        if (manifest is null) throw new ArgumentNullException(nameof(manifest));

        var tree = new RangeTree(manifest);
        var canvasesById = manifest.Items.OfType<Canvas>().GroupBy(x => x.Id).ToDictionary(x => x.Key, x => x.First());

        var top = tree.Roots.Where(x => x.HasBehavior("top")).ToList();
        var entries = top.Count switch
        {
            0 => tree.Roots.SelectMany(x => CreateEntries(x, [])),
            1 => CreateChildEntries(top[0], [top[0].Id]),
            _ => top.SelectMany(x => CreateEntries(x, []))
        };
        return entries.ToList().AsReadOnly();

        // Within one structure every range appears once, which also ends circular references.
        List<TableOfContentsEntry> CreateEntries(Structure range, HashSet<string> visited)
        {
            if (HiddenBehaviors.Any(range.HasBehavior) || !visited.Add(range.Id)) return [];

            var children = CreateChildEntries(range, visited);
            if (!range.Label.Any(x => !string.IsNullOrWhiteSpace(x.Value))) return children;

            var canvases = tree.GetCanvasReferences(range).Select(CreateTarget).ToList().AsReadOnly();
            var target = range.StartCanvas is { } start ? CreateTarget(start) : canvases.FirstOrDefault();
            return [new TableOfContentsEntry(range, target, canvases, children.AsReadOnly())];
        }

        List<TableOfContentsEntry> CreateChildEntries(Structure range, HashSet<string> visited)
        {
            return tree.GetChildren(range).SelectMany(x => CreateEntries(x, visited)).ToList();
        }

        CanvasTarget CreateTarget(string reference)
        {
            var (id, fragment) = CanvasGeometry.SplitFragment(reference);
            return new CanvasTarget(id, canvasesById.TryGetValue(id, out var canvas) ? CanvasGeometry.ParseRegion(fragment, canvas) : null);
        }
    }
}
