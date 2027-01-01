namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     Replaces the value of a property. It goes back and forth between the values as the document stores them, not as
///     they were passed: lists are compared by instance, and a copy would count as a change.
/// </summary>
internal sealed class ValueEdit<T>(object target, string property, Func<T> get, Action<T> set, T value, Func<T, T, bool> areEqual) : IEditCommand
{
    private readonly object _target = target;
    private readonly string _property = property;
    private bool _isDone;
    private T _before = default!;
    private T _after = default!;

    public bool Do()
    {
        if (_isDone)
        {
            set(_after);
            return true;
        }

        _before = get();
        if (areEqual(_before, value)) return false;

        set(value);
        _after = get();
        _isDone = true;
        return true;
    }

    public void Undo()
    {
        set(_before);
    }

    public bool TryMerge(IEditCommand next)
    {
        if (next is not ValueEdit<T> other || !ReferenceEquals(other._target, _target) || other._property != _property) return false;

        _after = other._after;
        return true;
    }
}
