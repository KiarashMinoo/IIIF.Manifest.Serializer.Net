using System.ComponentModel.DataAnnotations.Schema;
using IIIF.Manifests.Serializer.Helpers;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Shared.Trackable.Objects;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Properties.MetadataProperty;

public sealed class Metadata : TrackableObject<Metadata>
{
    public const string LabelJName = "label";
    public const string ValueJName = "value";

    /// <summary>
    ///     Parameterless constructor for materialization by EF Core (or other reflection-based ORMs) - not for
    ///     application code, which should always go through the other constructor overloads.
    /// </summary>
    private Metadata()
    {
    }

    [JsonConstructor]
    private Metadata(IReadOnlyCollection<Label> label)
    {
        Labels = label ?? [];
    }

    public Metadata(string label, MetadataValue.MetadataValue value)
    {
        Label = label;
        Value = [value];
    }

    /// <summary>Creates an entry whose label has a language, or several ones.</summary>
    public Metadata(IReadOnlyCollection<Label> labels, IReadOnlyCollection<MetadataValue.MetadataValue> values)
    {
        if (values is null) throw new ArgumentNullException(nameof(values));

        Labels = labels ?? throw new ArgumentNullException(nameof(labels));
        Value = [.. values];
    }

    public Metadata(string label, string value) : this(label, new MetadataValue.MetadataValue(value))
    {
    }

    public Metadata(string label, string value, string language) : this(label, new MetadataValue.MetadataValue(value, language))
    {
    }

    /// <summary>The text of the first label. <see cref="Labels" /> has all of them, with their languages.</summary>
    [JsonIgnore]
    public string Label
    {
        get => GetElementValue(x => x.Label)!;
        private set => SetElementValue(value);
    }

    /// <summary>
    ///     The label in all its languages. The text of the first one is stored in <see cref="Label" />, so that change tracking
    ///     and object-relational mappings keep finding it under that name.
    /// </summary>
    [NotMapped]
    [JsonProperty(LabelJName)]
    [JsonConverter(typeof(ObjectArrayJsonConverter))]
    public IReadOnlyCollection<Label> Labels
    {
        get
        {
            if (string.IsNullOrEmpty(Label)) return [.. FurtherLabels];

            return [LabelLanguage is null ? new Label(Label) : new Label(Label, LabelLanguage), .. FurtherLabels];
        }
        private set
        {
            var first = value.FirstOrDefault();
            Label = first?.Value ?? string.Empty;
            LabelLanguage = first?.Language;
            if (value.Count > 1 || FurtherLabels.Count > 0) FurtherLabels = [.. value.Skip(1)];
        }
    }

    [JsonIgnore]
    private string? LabelLanguage
    {
        get => GetElementValue(x => x.LabelLanguage);
        set => SetElementValue(value);
    }

    [JsonIgnore]
    private IReadOnlyCollection<Label> FurtherLabels
    {
        get => GetElementValue(x => x.FurtherLabels) ?? [];
        set => SetElementValue(value);
    }

    [JsonProperty(ValueJName)]
    [JsonConverter(typeof(ObjectArrayJsonConverter))]
    public IReadOnlyCollection<MetadataValue.MetadataValue> Value
    {
        get => GetElementValue(x => x.Value);
        private set => SetElementValue(value);
    }

    /// <summary>Adds a label after the existing ones, usually the same in another language.</summary>
    public Metadata AddLabel(Label label)
    {
        Labels = [.. Labels, label];
        return this;
    }

    public Metadata AddValue(MetadataValue.MetadataValue value)
    {
        Value = Value.With(value);
        return this;
    }

    public Metadata AddValue(string value, string language)
    {
        return AddValue(new MetadataValue.MetadataValue(value, language));
    }

    public Metadata AddValue(string value)
    {
        return AddValue(new MetadataValue.MetadataValue(value));
    }

    public Metadata ResetValue(MetadataValue.MetadataValue value)
    {
        Value = [value];
        return this;
    }

    public Metadata ResetValue(string value, string language)
    {
        return ResetValue(new MetadataValue.MetadataValue(value, language));
    }

    public Metadata ResetValue(string value)
    {
        return ResetValue(new MetadataValue.MetadataValue(value));
    }
}