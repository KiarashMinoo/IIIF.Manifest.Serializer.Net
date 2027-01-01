using IIIF.Manifests.Serializer.Shared.Trackable.Collections;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     Inserts, removes, moves, or replaces an item of a list in the document. It changes the list in place, like
///     <c>InsertItem</c> and <c>RemoveItem</c> do, and always puts the same instance back: change tracking then sees that
///     nothing is different. Items are found by instance, since some types, such as labels, are equal without being the same.
/// </summary>
internal sealed class ListEdit<T> : IEditCommand where T : class
{
    private readonly Func<IReadOnlyCollection<T>> _getList;
    private readonly T? _removed;
    private readonly int? _index;
    private T? _inserted;
    private int _from;
    private int _to;
    private bool _isDone;

    private ListEdit(Func<IReadOnlyCollection<T>> getList, T? removed, T? inserted, int? index)
    {
        _getList = getList;
        _removed = removed;
        _inserted = inserted;
        _index = index;
    }

    private TrackableCollection<T> List => (TrackableCollection<T>)_getList();

    /// <summary>Inserts an item, by default at the end.</summary>
    public static ListEdit<T> Insert(Func<IReadOnlyCollection<T>> getList, T item, int? index = null)
    {
        return new ListEdit<T>(getList, null, item, index);
    }

    public static ListEdit<T> Remove(Func<IReadOnlyCollection<T>> getList, T item)
    {
        return new ListEdit<T>(getList, item, null, null);
    }

    /// <summary>Moves an item to the index it has after the move.</summary>
    public static ListEdit<T> Move(Func<IReadOnlyCollection<T>> getList, T item, int index)
    {
        return new ListEdit<T>(getList, item, item, index);
    }

    public static ListEdit<T> Replace(Func<IReadOnlyCollection<T>> getList, T item, T replacement)
    {
        return new ListEdit<T>(getList, item, replacement, null);
    }

    public bool Do()
    {
        if (!_isDone && !Prepare()) return false;

        _isDone = true;
        Apply(_removed, _inserted, _from, _to);
        return true;
    }

    public void Undo()
    {
        Apply(_inserted, _removed, _to, _from);
    }

    public bool TryMerge(IEditCommand next)
    {
        // Only for a replacement that is replaced again, as it happens while typing.
        if (next is not ListEdit<T> other || !IsReplacement(this) || !IsReplacement(other) || !ReferenceEquals(other._removed, _inserted)) return false;

        _inserted = other._inserted;
        return true;

        static bool IsReplacement(ListEdit<T> edit)
        {
            return edit._removed is not null && edit._inserted is not null && !ReferenceEquals(edit._removed, edit._inserted);
        }
    }

    // Positions are only known now, since the command may be part of a group.
    private bool Prepare()
    {
        var list = List;
        if (_removed is not null)
        {
            _from = IndexOf(list, _removed);
            if (_from < 0) throw new InvalidOperationException("The item isn't in the list.");
        }

        if (_inserted is null) return true;

        var isMove = ReferenceEquals(_removed, _inserted);
        if (!isMove && IndexOf(list, _inserted) >= 0) throw new InvalidOperationException("The item is already in the list.");

        _to = _index ?? (_removed is null ? list.Count : _from);
        if (_to < 0 || _to > (isMove ? list.Count - 1 : list.Count)) throw new ArgumentOutOfRangeException("index", _to, "The position isn't in the list.");

        return !isMove || _from != _to;
    }

    // If something else has changed the list, this does what is still possible.
    private void Apply(T? remove, T? insert, int from, int to)
    {
        var list = List;
        if (remove is not null)
        {
            if (from >= list.Count || !ReferenceEquals(((IList<T>)list)[from], remove)) from = IndexOf(list, remove);

            if (ReferenceEquals(remove, insert))
            {
                if (from >= 0) list.Move(from, Math.Min(to, list.Count - 1));
                return;
            }

            if (from >= 0) ((IList<T>)list).RemoveAt(from);
        }

        if (insert is not null) ((IList<T>)list).Insert(Math.Min(to, list.Count), insert);
    }

    private static int IndexOf(TrackableCollection<T> list, T item)
    {
        var index = 0;
        foreach (var other in (IEnumerable<T>)list)
        {
            if (ReferenceEquals(other, item)) return index;
            index++;
        }

        return -1;
    }
}
