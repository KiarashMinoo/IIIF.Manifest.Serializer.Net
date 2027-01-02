using System.ComponentModel.DataAnnotations.Schema;
using IIIF.Manifests.Serializer.Properties;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Shared;

/// <summary>
///     A link whose label can have several languages. The derived types keep their own <c>Label</c>, the text of the first
///     one, so that change tracking and object-relational mappings keep finding it under that name.
/// </summary>
public abstract class LabeledLink<TLink> : FormattableItem<TLink>
    where TLink : LabeledLink<TLink>
{
    private const string LabelsJName = "label";

    /// <summary>
    ///     Parameterless constructor for materialization by EF Core (or other reflection-based ORMs) - not for
    ///     application code, which should always go through the other constructor overloads.
    /// </summary>
    private protected LabeledLink()
    {
    }

    private protected LabeledLink(string id) : base(id)
    {
    }

    /// <summary>The label in all its languages.</summary>
    [NotMapped]
    [JsonProperty(LabelsJName)]
    [JsonConverter(typeof(ObjectArrayJsonConverter))]
    public IReadOnlyCollection<Label> Labels
    {
        get
        {
            if (string.IsNullOrEmpty(FirstLabel)) return [.. FurtherLabels];

            return [LabelLanguage is null ? new Label(FirstLabel) : new Label(FirstLabel, LabelLanguage), .. FurtherLabels];
        }
        private protected set
        {
            var first = value.FirstOrDefault();
            FirstLabel = first?.Value;
            if (LabelLanguage != first?.Language) LabelLanguage = first?.Language;
            if (value.Count > 1 || FurtherLabels.Count > 0) FurtherLabels = [.. value.Skip(1)];
        }
    }

    /// <summary>The <c>Label</c> of the derived type.</summary>
    private protected abstract string? FirstLabel { get; set; }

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

    /// <summary>Adds a label after the existing ones, usually the same in another language.</summary>
    public TLink AddLabel(Label label)
    {
        if (label is null) throw new ArgumentNullException(nameof(label));

        Labels = [.. Labels, label];
        return (TLink)this;
    }

    internal TLink SetLabels(IReadOnlyCollection<Label> labels)
    {
        Labels = labels;
        return (TLink)this;
    }
}
