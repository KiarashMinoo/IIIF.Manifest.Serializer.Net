using System.Collections;
using System.ComponentModel;
using IIIF.Manifests.Serializer.ChangeTracking;
using IIIF.Manifests.Serializer.Shared.Trackable.Core;
using IIIF.Manifests.Serializer.Shared.Trackable.Notifications;

namespace IIIF.Manifests.Serializer.Shared.Trackable.Collections;

public interface ITrackableCollection :
    ICollection,
    IList
{
    event TrackableCollectionChangingEventHandler? CollectionChanging;
    event TrackableCollectionChangedEventHandler? CollectionChanged;
}

public interface ITrackableCollection<T> :
    ITrackableCollection,
    ICollection<T>,
    IList<T>,
    IReadOnlyCollection<T>;

public partial class TrackableCollection :
    Core.TrackableObject,
    ITrackableCollection,
    ICollection,
    IList
{
    private readonly List<IElementDescriptor> _items = [];

    /// <summary>
    ///     The items as last accepted, in their order and including those removed since then. Null until an item is
    ///     removed, inserted, or moved: before that, they are the items that aren't <see cref="ModificationType.Added" />.
    /// </summary>
    private List<IElementDescriptor>? _baseline;

    private readonly ChangeNotificationSubscription _itemSubscription;
    private readonly Func<object?, IElementDescriptor> _descriptorFactory;
    private readonly IEqualityComparer _equalityComparer;

    public event TrackableCollectionChangingEventHandler? CollectionChanging;
    public event TrackableCollectionChangedEventHandler? CollectionChanged;

    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;

    bool IList.IsFixedSize => false;

    object? IList.this[int index]
    {
        get => GetAtIndex(index).Value;
        set => SetAtCore(index, value);
    }

    public int Count => _items.Count;
    public bool IsReadOnly => false;

    internal TrackableCollection(Func<object?, IElementDescriptor> descriptorFactory, IEqualityComparer equalityComparer)
    {
        _descriptorFactory = descriptorFactory;
        _equalityComparer = equalityComparer;

        _itemSubscription = new ChangeNotificationSubscription(
            OnNestedCollectionChanging, OnNestedCollectionChanged, OnItemPropertyChanging, OnItemPropertyChanged);
    }

    internal TrackableCollection(Func<object?, IElementDescriptor> descriptorFactory, IEnumerable items, IEqualityComparer equalityComparer) : this(descriptorFactory, equalityComparer)
    {
        if (items is null) throw new ArgumentNullException(nameof(items));

        foreach (var item in items)
        {
            AddFast(item);
        }
    }

    public TrackableCollection() : this(item => new ElementDescriptor(item), EqualityComparer<object?>.Default)
    {
    }


    protected virtual void OnCollectionChanging(object? item, CollectionChangeType changeType, int index)
    {
        var args = new TrackableCollectionChangingEventArgs(item, changeType, index);
        CollectionChanging?.Invoke(this, args);
    }

    protected virtual void OnCollectionChanged(object? item, CollectionChangeType changeType, int index)
    {
        var args = new TrackableCollectionChangedEventArgs(item, changeType, index);
        CollectionChanged?.Invoke(this, args);
    }

    private void OnNestedCollectionChanging(object? sender, TrackableCollectionChangingEventArgs e)
    {
        OnCollectionChanging(sender, e.ChangeType, FindIndex(sender));
    }

    private void OnNestedCollectionChanged(object? sender, TrackableCollectionChangedEventArgs e)
    {
        OnCollectionChanged(sender, e.ChangeType, FindIndex(sender));
    }

    protected virtual void OnItemPropertyChanging(object? sender, PropertyChangingEventArgs e)
    {
        OnCollectionChanging(sender, CollectionChangeType.Changed, FindIndex(sender));
    }

    protected virtual void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnCollectionChanged(sender, CollectionChangeType.Changed, FindIndex(sender));
    }

    protected internal void SubscribeItem(object? item)
    {
        _itemSubscription.Attach(item);
    }

    protected internal void UnsubscribeItem(object? item)
    {
        _itemSubscription.Detach(item);
    }

    protected internal virtual IElementDescriptor GetAtIndex(int index)
    {
        return _items[index];
    }

    protected internal virtual int FindIndex(object? item)
    {
        // Hand-written loop instead of List<T>.FindIndex(predicate) - this runs on every add/remove
        // and on every property change of every item already in the collection (see
        // OnItemPropertyChanging/Changed below), so avoiding a per-call closure allocation matters.
        for (var i = 0; i < _items.Count; i++)
            if (_equalityComparer.Equals(_items[i].Value, item))
                return i;

        return -1;
    }

    protected internal virtual IElementDescriptor AddFast(object? item)
    {
        SubscribeItem(item);
        var descriptor = _descriptorFactory(item);
        _items.Add(descriptor);
        return descriptor;
    }

    protected internal virtual int AddCore(object? item)
    {
        var index = Count;
        InsertCore(index, item);
        return index;
    }

    int IList.Add(object? item) => AddCore(item!);

    protected internal virtual bool ClearCore()
    {
        // Walk backwards by index rather than delegating to RemoveCore(item) per element - that
        // would re-run FindIndex's linear scan for every item, turning a bulk clear into O(n^2).
        for (var index = _items.Count - 1; index >= 0; index--)
            RemoveAtCore(index);

        return true;
    }

    void IList.Clear() => ClearCore();

    bool IList.Contains(object? item) => FindIndex(item) >= 0;

    int IList.IndexOf(object? item) => FindIndex(item);

    protected internal virtual void InsertCore(int index, object? item)
    {
        if (IsReadOnly) throw new InvalidOperationException("Cannot add items to read-only collection");
        if (index < 0 || index > Count) throw new ArgumentOutOfRangeException(nameof(index));

        // Appended items can't affect the order of the accepted ones, and don't need the list.
        if (index < Count) CaptureBaseline();

        OnCollectionChanging(item, CollectionChangeType.Added, index);

        SubscribeItem(item);
        var descriptor = FindRemoved(item);
        if (descriptor is null)
        {
            descriptor = _descriptorFactory(item);
            descriptor.SetModificationType(ModificationType.Added);
        }
        else
        {
            descriptor.SetModificationType(ModificationType.Unchanged);
        }

        _items.Insert(index, descriptor);

        OnCollectionChanged(item, CollectionChangeType.Added, index);
    }

    void IList.Insert(int index, object? item) => InsertCore(index, item);

    protected internal virtual bool RemoveCore(object? item)
    {
        if (IsReadOnly) return false;

        var index = FindIndex(item);
        return index >= 0 && RemoveAtCore(index);
    }

    protected internal virtual bool RemoveAtCore(int index)
    {
        var descriptor = GetAtIndex(index);
        OnCollectionChanging(descriptor.Value, CollectionChangeType.Removed, index);
        UnsubscribeItem(descriptor.Value);

        if (descriptor.ModificationType != ModificationType.Added)
        {
            CaptureBaseline();
            descriptor.SetModificationType(ModificationType.Removed);
        }

        _items.RemoveAt(index);

        OnCollectionChanged(descriptor.Value, CollectionChangeType.Removed, index);
        return true;
    }

    /// <summary>
    ///     Replaces an item, which counts as removing it and adding the other one, for events as well as for changes.
    /// </summary>
    protected internal virtual void SetAtCore(int index, object? item)
    {
        if (IsReadOnly) throw new InvalidOperationException("Cannot replace items of read-only collection");
        if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));

        var current = GetAtIndex(index).Value;
        if (ReferenceEquals(current, item) || (item is string or ValueType && item.Equals(current))) return;

        RemoveAtCore(index);
        InsertCore(index, item);
    }

    /// <summary>
    ///     Moves an item, which raises a single <see cref="CollectionChangeType.Changed" /> event with its new index.
    /// </summary>
    protected internal virtual void MoveCore(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= Count) throw new ArgumentOutOfRangeException(nameof(fromIndex));
        if (toIndex < 0 || toIndex >= Count) throw new ArgumentOutOfRangeException(nameof(toIndex));
        if (fromIndex == toIndex) return;

        CaptureBaseline();
        var descriptor = GetAtIndex(fromIndex);
        OnCollectionChanging(descriptor.Value, CollectionChangeType.Changed, fromIndex);

        _items.RemoveAt(fromIndex);
        _items.Insert(toIndex, descriptor);

        OnCollectionChanged(descriptor.Value, CollectionChangeType.Changed, toIndex);
    }

    private void CaptureBaseline()
    {
        _baseline ??= _items.Where(x => x.ModificationType != ModificationType.Added).ToList();
    }

    /// <summary>
    ///     Finds an accepted item that was removed and is now added again, so that undoing a removal leaves no change.
    /// </summary>
    private IElementDescriptor? FindRemoved(object? item)
    {
        return _baseline?.Find(x => x.ModificationType == ModificationType.Removed && ReferenceEquals(x.Value, item));
    }

    void IList.Remove(object? item) => RemoveCore(item);

    void IList.RemoveAt(int index) => RemoveAtCore(index);

    protected internal virtual void CopyToCore(Array array, int arrayIndex)
    {
        for (var i = 0; i < _items.Count; i++)
            array.SetValue(_items[i].Value, arrayIndex + i);
    }

    void ICollection.CopyTo(Array array, int arrayIndex) => CopyToCore(array, arrayIndex);

    protected internal virtual IEnumerator<T> GetEnumerator<T>()
    {
        foreach (var descriptor in _items)
            if (descriptor.Value is T typedValue)
                yield return typedValue;
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator<object>();
    }
    
    public static TrackableCollection Empty => new();
}

public partial class TrackableCollection<T> :
    Core.TrackableObject,
    ITrackableCollection<T>,
    ICollection,
    ICollection<T>,
    IList,
    IList<T>,
    IReadOnlyCollection<T>
{
    public static TrackableCollection<T> Empty => new();

    private static readonly Func<object?, IElementDescriptor> DescriptorFactory = item => new ElementDescriptor<T>(TypedItem(item));

    private readonly TrackableCollection _trackableCollection;

    public event TrackableCollectionChangingEventHandler? CollectionChanging
    {
        add => _trackableCollection.CollectionChanging += value;
        remove => _trackableCollection.CollectionChanging -= value;
    }

    public event TrackableCollectionChangedEventHandler? CollectionChanged
    {
        add => _trackableCollection.CollectionChanged += value;
        remove => _trackableCollection.CollectionChanged -= value;
    }

    // Change-tracking state lives on the wrapped _trackableCollection, not on this wrapper (which
    // has no ElementDescriptors of its own) - delegate rather than let the TrackableObject base
    // walk an always-empty dictionary here.
    internal override bool HasChangesCore(HashSet<object> visited) => _trackableCollection.HasChangesCore(visited);

    internal override void GetChangesCore(List<IiifChangeEntry> entries, HashSet<object> visited, DateTimeOffset changedAtUtc)
        => _trackableCollection.GetChangesCore(entries, visited, changedAtUtc);

    internal override void ClearChangesCore(HashSet<object> visited) => _trackableCollection.ClearChangesCore(visited);

    bool ICollection.IsSynchronized => ((ICollection)_trackableCollection).IsSynchronized;
    object ICollection.SyncRoot => ((ICollection)_trackableCollection).SyncRoot;

    bool IList.IsFixedSize => ((IList)_trackableCollection).IsFixedSize;

    object? IList.this[int index]
    {
        get => _trackableCollection.GetAtIndex(index).Value;
        set => _trackableCollection.SetAtCore(index, TypedItem(value));
    }

    T IList<T>.this[int index]
    {
        get => TypedItem(_trackableCollection.GetAtIndex(index).Value);
        set => _trackableCollection.SetAtCore(index, value);
    }

    public int Count => _trackableCollection.Count;
    public bool IsReadOnly => _trackableCollection.IsReadOnly;

    public TrackableCollection()
    {
        _trackableCollection = new TrackableCollection(DescriptorFactory, EqualityComparer<T>.Default);
    }

    public TrackableCollection(IEnumerable<T> items)
    {
        _trackableCollection = new TrackableCollection(DescriptorFactory, items, EqualityComparer<T>.Default);
    }

    private static T TypedItem(object? item)
    {
        return item is not T typedItem
            ? throw new ArgumentException("Cannot add item to trackable collection", nameof(item))
            : typedItem;
    }

    int IList.Add(object? item) => _trackableCollection.AddCore(TypedItem(item));
    void ICollection<T>.Add(T item) => _trackableCollection.AddCore(item);

    void IList.Clear() => _trackableCollection.ClearCore();
    void ICollection<T>.Clear() => _trackableCollection.ClearCore();

    bool IList.Contains(object? item) => _trackableCollection.FindIndex(TypedItem(item)) >= 0;
    bool ICollection<T>.Contains(T item) => _trackableCollection.FindIndex(item) >= 0;

    int IList.IndexOf(object? item) => _trackableCollection.FindIndex(item);
    int IList<T>.IndexOf(T item) => _trackableCollection.FindIndex(item);

    void IList.Insert(int index, object? item) => _trackableCollection.InsertCore(index, TypedItem(item));
    void IList<T>.Insert(int index, T item) => _trackableCollection.InsertCore(index, item);

    void IList.Remove(object? item) => _trackableCollection.RemoveCore(TypedItem(item));
    bool ICollection<T>.Remove(T item) => _trackableCollection.RemoveCore(item);

    void IList.RemoveAt(int index) => _trackableCollection.RemoveAtCore(index);
    void IList<T>.RemoveAt(int index) => _trackableCollection.RemoveAtCore(index);

    /// <summary>Moves an item to another position, which is its index after the move.</summary>
    public void Move(int fromIndex, int toIndex) => _trackableCollection.MoveCore(fromIndex, toIndex);

    void ICollection.CopyTo(Array array, int arrayIndex) => _trackableCollection.CopyToCore(array, arrayIndex);
    void ICollection<T>.CopyTo(T[] array, int arrayIndex) => _trackableCollection.CopyToCore(array, arrayIndex);

    IEnumerator IEnumerable.GetEnumerator() => _trackableCollection.GetEnumerator<object>();
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => _trackableCollection.GetEnumerator<T>();
}