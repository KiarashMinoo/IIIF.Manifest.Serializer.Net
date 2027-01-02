namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     An entry of the table of contents, as shown to the user.
/// </summary>
internal sealed record ContentsItem(string Text, int Depth, CanvasTarget? Target, IReadOnlyList<ContentsItem> Children)
{
    /// <summary>Takes over entries with the texts in the user's language.</summary>
    public static IReadOnlyList<ContentsItem> Create(IEnumerable<TableOfContentsEntry> entries, int depth = 0)
    {
        // A label can have several lines, but a row has one.
        return entries.Select(x => new ContentsItem(LabelText.Get(x.Range.Label).ReplaceLineEndings(" "), depth, x.Target, Create(x.Children, depth + 1))).ToList();
    }

    /// <summary>Returns this entry and all below it, in reading order.</summary>
    public IEnumerable<ContentsItem> Flatten()
    {
        return Children.SelectMany(x => x.Flatten()).Prepend(this);
    }

    public override string ToString()
    {
        return Text;
    }
}
