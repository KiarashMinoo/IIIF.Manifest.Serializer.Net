using System.ComponentModel;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.MetadataProperty;
using IIIF.Manifests.Serializer.Properties.MetadataProperty.MetadataValue;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>A metadata entry, for two-way data binding. Changes are stored like those of a <see cref="TextRow" />.</summary>
public sealed class MetadataRow : INotifyPropertyChanged
{
    private MetadataList? _list;
    private string _label = "";

    internal MetadataRow(MetadataList list, Metadata? entry)
    {
        _list = list;
        Values = new TextList(() => _list is not null, () => _list?.Store(this));
        Entry = entry;
        if (entry is null) return;

        _label = entry.Label ?? "";
        Values.Reset(GetValues(entry));
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The label, in its first language. Changing it keeps the language, and the label in the other languages.</summary>
    public string Label
    {
        get => _label;
        set
        {
            value = TextRow.KeepLineBreaks(_label, value);
            if (_list is null || Values.IsUpdating || _label == value) return;

            _label = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
            _list?.Store(this);
        }
    }

    /// <summary>The values: several ones, or one in several languages.</summary>
    public TextList Values { get; }

    /// <summary>The entry in the document; null as long as there is no text.</summary>
    internal Metadata? Entry { get; set; }

    internal Metadata? CreateEntry()
    {
        var values = Values.Values.Select(x => x.Language is null ? new MetadataValue(x.Text) : new MetadataValue(x.Text, x.Language)).ToList();
        if (values.Count == 0 && !TextList.HasText(_label)) return null;

        return new Metadata(CreateLabels(), values.Count > 0 ? values : [new MetadataValue("")]);
    }

    private List<Label> CreateLabels()
    {
        var labels = Entry?.Labels.ToList() ?? [];
        var label = labels.FirstOrDefault() is { Language: { } language } ? new Label(_label, language) : new Label(_label);
        return [label, .. labels.Skip(1)];
    }

    internal void Update(Metadata entry)
    {
        Entry = entry;
        Values.Update(GetValues(entry));
        var label = entry.Label ?? "";
        if (_label == label) return;

        _label = label;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
    }

    internal void Detach()
    {
        _list = null;
    }

    private static IEnumerable<(string, string?)> GetValues(Metadata entry)
    {
        return entry.Value.Select(x => (x.Value, x.Language));
    }
}
