using System.ComponentModel;
using IIIF.Manifests.Serializer.Shared;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     The selected parts of a document. Share one between the trees, the canvas, and everything else that shows or
///     changes the selection. Items are told apart by instance, since ids can repeat. Not thread-safe: use it from the
///     UI thread.
/// </summary>
public sealed class SelectionModel : INotifyPropertyChanged
{
    private List<IBaseItem> _items = [];

    /// <summary>Raised once for every change of <see cref="Items" />.</summary>
    public event EventHandler? Changed;

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    ///     Whether several items can be selected. False by default: adding an item then replaces the selected one.
    ///     Turning it off keeps only <see cref="Current" />.
    /// </summary>
    public bool AllowsMultiple
    {
        get;
        set
        {
            if (field == value) return;

            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AllowsMultiple)));
            if (!value && _items.Count > 1) SetItems([_items[^1]]);
        }
    }

    /// <summary>The selected items, in the order they were selected. Every change creates a new list.</summary>
    public IReadOnlyList<IBaseItem> Items => _items.AsReadOnly();

    /// <summary>The item selected last, e.g. to show its properties; null if nothing is selected.</summary>
    public IBaseItem? Current => _items.LastOrDefault();

    /// <summary>Whether an item is selected.</summary>
    public bool Contains(IBaseItem item)
    {
        return _items.Contains(item);
    }

    /// <summary>Selects an item instead of the ones selected so far.</summary>
    public void Select(IBaseItem item)
    {
        Select([item ?? throw new ArgumentNullException(nameof(item))]);
    }

    /// <summary>
    ///     Selects items instead of the ones selected so far. Without <see cref="AllowsMultiple" />, only the last one
    ///     is selected.
    /// </summary>
    public void Select(IEnumerable<IBaseItem> items)
    {
        if (items is null) throw new ArgumentNullException(nameof(items));

        var selected = items.Distinct().ToList();
        SetItems(AllowsMultiple ? selected : selected.TakeLast(1).ToList());
    }

    /// <summary>Adds an item to the selection. Without <see cref="AllowsMultiple" />, it replaces the selected one.</summary>
    public void Add(IBaseItem item)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));

        if (!Contains(item)) Select(_items.Append(item));
    }

    /// <summary>Removes an item from the selection, if it is selected.</summary>
    public void Remove(IBaseItem item)
    {
        RemoveAll(x => x == item);
    }

    /// <summary>Selects an item, or removes it from the selection, like a click with Ctrl held down.</summary>
    public void Toggle(IBaseItem item)
    {
        if (Contains(item)) Remove(item);
        else Add(item);
    }

    /// <summary>Selects nothing.</summary>
    public void Clear()
    {
        SetItems([]);
    }

    internal void RemoveAll(Func<IBaseItem, bool> predicate)
    {
        SetItems(_items.Where(x => !predicate(x)).ToList());
    }

    private void SetItems(List<IBaseItem> items)
    {
        if (items.SequenceEqual(_items)) return;

        var current = Current;
        _items = items;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Items)));
        if (Current != current) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Current)));
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
