using System.Collections.ObjectModel;
using IIIF.Manifests.Serializer.Properties.MetadataProperty;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     The metadata entries of a resource, for a list of fields. Like in a <see cref="TextList" />, rows without any text
///     aren't stored.
/// </summary>
public sealed class MetadataList
{
    private readonly ObservableCollection<MetadataRow> _rows = [];
    private readonly Func<InspectedNode?> _getNode;
    private readonly Action<IEditCommand, bool> _execute;

    internal MetadataList(Func<InspectedNode?> getNode, Action<IEditCommand, bool> execute)
    {
        _getNode = getNode;
        _execute = execute;
        Rows = new ReadOnlyObservableCollection<MetadataRow>(_rows);
    }

    /// <summary>The rows, for data binding.</summary>
    public ReadOnlyObservableCollection<MetadataRow> Rows { get; }

    private InspectedNode Node => _getNode() ?? throw new InvalidOperationException("This property can't be edited.");

    /// <summary>Adds an empty row at the end, with one empty value.</summary>
    /// <exception cref="InvalidOperationException">What is selected has no metadata that can be edited.</exception>
    public MetadataRow Add()
    {
        _ = Node;
        var row = new MetadataRow(this, null);
        row.Values.Add();
        _rows.Add(row);
        return row;
    }

    /// <summary>Removes a row and its entry.</summary>
    public void Remove(MetadataRow row)
    {
        if (row is null) throw new ArgumentNullException(nameof(row));
        if (!_rows.Remove(row)) return;

        row.Detach();
        if (row.Entry is { } entry) _execute(Node.RemoveMetadata(entry), false);
    }

    /// <summary>Moves a row. <paramref name="index" /> is its position after the move.</summary>
    public void Move(MetadataRow row, int index)
    {
        if (row is null) throw new ArgumentNullException(nameof(row));

        var from = _rows.IndexOf(row);
        if (from < 0) throw new InvalidOperationException("The row isn't in the list.");
        if (index < 0 || index >= _rows.Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (from == index) return;

        _rows.Move(from, index);
        if (row.Entry is { } entry) _execute(Node.MoveMetadata(entry, GetEntryIndex(row)), false);
    }

    /// <summary>Called by a row after the user has changed it.</summary>
    internal void Store(MetadataRow row)
    {
        var previous = row.Entry;
        var entry = row.CreateEntry();
        if (previous is null && entry is null) return;

        // Set before the document changes, so that Update finds the row.
        row.Entry = entry;
        var command = previous is null ? Node.InsertMetadata(entry!, GetEntryIndex(row))
            : entry is null ? Node.RemoveMetadata(previous)
            : Node.ReplaceMetadata(previous, entry);
        _execute(command, true);
    }

    internal void Reset(IEnumerable<Metadata> entries)
    {
        foreach (var row in _rows) row.Detach();
        _rows.Clear();
        foreach (var entry in entries) _rows.Add(new MetadataRow(this, entry));
    }

    /// <summary>Takes over what the document says now. Rows are kept as far as possible, and with them the focus.</summary>
    internal void Update(IReadOnlyCollection<Metadata> entries)
    {
        var previous = _rows.Where(x => x.Entry is not null).ToList();
        if (!previous.Select(x => x.Entry).SequenceEqual(entries))
        {
            var known = previous.ToDictionary(x => x.Entry!);
            var current = entries.ToHashSet();
            var rows = entries.Select((entry, i) =>
                known.GetValueOrDefault(entry)
                // The entry was replaced, e.g. by undoing what was typed.
                ?? (i < previous.Count && !current.Contains(previous[i].Entry!) ? previous[i] : new MetadataRow(this, entry))).ToList();

            foreach (var row in _rows.Except(rows).ToList())
            {
                row.Detach();
                _rows.Remove(row);
            }

            for (var i = 0; i < rows.Count; i++)
            {
                var index = _rows.IndexOf(rows[i]);
                if (index < 0) _rows.Insert(i, rows[i]);
                else if (index != i) _rows.Move(index, i);
            }
        }

        foreach (var (row, entry) in _rows.Where(x => x.Entry is not null).Zip(entries, (row, entry) => (row, entry)).ToList()) row.Update(entry);
    }

    private int GetEntryIndex(MetadataRow row)
    {
        return _rows.TakeWhile(x => x != row).Count(x => x.Entry is not null);
    }
}
