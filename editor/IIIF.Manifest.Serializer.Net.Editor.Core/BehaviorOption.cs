using System.ComponentModel;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>A behavior that a resource can have, for a check box.</summary>
public sealed class BehaviorOption : INotifyPropertyChanged
{
    private Action<string, bool>? _store;
    private bool _isSelected;

    internal BehaviorOption(string value, bool isValid, bool isSelected, Action<string, bool> store)
    {
        Value = value;
        IsValid = isValid;
        _isSelected = isSelected;
        _store = store;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The value, such as <c>paged</c>.</summary>
    public string Value { get; }

    /// <summary>
    ///     Whether the Presentation API lists the value for this type of resource. Others are only offered if the document
    ///     has them.
    /// </summary>
    public bool IsValid { get; }

    /// <summary>Whether the resource has the behavior. Setting it is one step to undo.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value) _store?.Invoke(Value, value);
        }
    }

    internal void Update(bool isSelected)
    {
        if (_isSelected == isSelected) return;

        _isSelected = isSelected;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
    }

    internal void Detach()
    {
        _store = null;
    }
}
