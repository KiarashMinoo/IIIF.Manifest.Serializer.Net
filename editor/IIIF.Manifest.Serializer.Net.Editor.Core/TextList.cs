using System.Collections.ObjectModel;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     The texts of a property in all their languages, for a list of text fields. Rows without text aren't stored in the
///     document. They stay in the list until another resource is shown, so that they can be filled in.
/// </summary>
public sealed class TextList
{
    private readonly ObservableCollection<TextRow> _rows = [];
    private readonly Func<bool> _canEdit;
    private readonly Action _store;
    private bool _isUpdating;

    internal TextList(Func<bool> canEdit, Action store)
    {
        _canEdit = canEdit;
        _store = store;
        Rows = new ReadOnlyObservableCollection<TextRow>(_rows);
    }

    /// <summary>The rows, for data binding.</summary>
    public ReadOnlyObservableCollection<TextRow> Rows { get; }

    /// <summary>What is or should be stored: the rows with text.</summary>
    internal IEnumerable<(string Text, string? Language)> Values => _rows.Where(x => HasText(x.Text)).Select(x => (x.Text, x.Language));

    /// <summary>Adds a row at the end.</summary>
    /// <param name="text">Its text, which can also be filled in later.</param>
    /// <param name="language">Its language, such as <c>en</c>; null if unknown or none.</param>
    /// <exception cref="InvalidOperationException">The property can't be edited for what is selected.</exception>
    public TextRow Add(string text = "", string? language = null)
    {
        if (!_canEdit()) throw new InvalidOperationException("This property can't be edited.");

        var row = new TextRow(this, text ?? "", language);
        _rows.Add(row);
        if (HasText(row.Text)) Store();
        return row;
    }

    /// <summary>Removes a row with its text.</summary>
    public void Remove(TextRow row)
    {
        if (row is null) throw new ArgumentNullException(nameof(row));
        if (!_rows.Remove(row)) return;

        row.Detach();
        if (HasText(row.Text)) Store();
    }

    internal static bool HasText(string? text)
    {
        return !string.IsNullOrWhiteSpace(text);
    }

    /// <summary>Called by a row after the user has changed it.</summary>
    internal void Store()
    {
        _store();
    }

    /// <summary>Whether a row may be changed. A bound control may write back what it is just being told.</summary>
    internal bool IsUpdating => _isUpdating;

    /// <summary>Shows other texts in new rows. What a control still writes to an old one is then ignored.</summary>
    internal void Reset(IEnumerable<(string Text, string? Language)> values)
    {
        foreach (var row in _rows) row.Detach();
        _rows.Clear();
        foreach (var (text, language) in values.Where(x => HasText(x.Text))) _rows.Add(new TextRow(this, text, language));
    }

    /// <summary>Takes over what the document says now. Rows are kept as far as possible, and with them the focus.</summary>
    internal void Update(IEnumerable<(string Text, string? Language)> values)
    {
        var stored = values.Where(x => HasText(x.Text)).Select(x => (x.Text, TextRow.Normalize(x.Language))).ToList();
        if (stored.SequenceEqual(Values)) return;

        _isUpdating = true;
        try
        {
            for (var i = 0; i < stored.Count; i++)
                if (i < _rows.Count) _rows[i].Update(stored[i].Item1, stored[i].Item2);
                else _rows.Add(new TextRow(this, stored[i].Item1, stored[i].Item2));

            while (_rows.Count > stored.Count)
            {
                _rows[^1].Detach();
                _rows.RemoveAt(_rows.Count - 1);
            }
        }
        finally
        {
            _isUpdating = false;
        }
    }
}
