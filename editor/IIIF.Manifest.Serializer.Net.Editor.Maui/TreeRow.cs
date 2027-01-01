using System.Collections.Specialized;
using System.ComponentModel;
using IIIF.Manifests.Serializer.Shared;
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

    public string Text => GetText(Node.Label, Node.Item);

    /// <summary>Returns the label of a resource, or something short if it has none.</summary>
    public static string GetText(IReadOnlyCollection<Properties.Label> labels, IBaseItem item)
    {
        return LabelText.Get(labels) is { Length: > 0 } label ? label : Shorten(item.Id);
    }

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

    // The ids of a document begin alike, and Windows can only cut off the end of a text.
    private static string Shorten(string id)
    {
        var parts = id.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 2 ? id : string.Join('/', parts[^2..]);
    }

    private void Notify(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
