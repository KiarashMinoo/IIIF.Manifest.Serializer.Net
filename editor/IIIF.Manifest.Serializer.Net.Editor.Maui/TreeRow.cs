using System.Collections.Specialized;
using System.ComponentModel;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>
///     A visible row of a <see cref="TreeList" />.
/// </summary>
internal sealed class TreeRow : INotifyPropertyChanged, IDisposable
{
    private const double Indentation = 20;

    private readonly Action _structureChanged;

    public TreeRow(ResourceNode node, int depth, Action structureChanged)
    {
        Node = node;
        Margin = new Thickness(depth * Indentation, 0, 0, 0);
        _structureChanged = structureChanged;
        Node.PropertyChanged += OnNodeChanged;
        ((INotifyCollectionChanged)Node.Children).CollectionChanged += OnChildrenChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ResourceNode Node { get; }

    public Thickness Margin { get; private set; }

    public bool HasChildren => Node.Children.Count > 0;

    public string Arrow => Node.IsExpanded ? "▾" : "▸";

    public string Text => LabelText.Get(Node.Label) is { Length: > 0 } label ? label : Node.Item.Id;

    public void SetDepth(int depth)
    {
        var margin = new Thickness(depth * Indentation, 0, 0, 0);
        if (Margin == margin) return;

        Margin = margin;
        Notify(nameof(Margin));
    }

    public void Dispose()
    {
        Node.PropertyChanged -= OnNodeChanged;
        ((INotifyCollectionChanged)Node.Children).CollectionChanged -= OnChildrenChanged;
    }

    private void OnNodeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ResourceNode.Label)) Notify(nameof(Text));
        if (e.PropertyName != nameof(ResourceNode.IsExpanded)) return;

        Notify(nameof(Arrow));
        _structureChanged();
    }

    private void OnChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Notify(nameof(HasChildren));
        if (Node.IsExpanded) _structureChanged();
    }

    private void Notify(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
