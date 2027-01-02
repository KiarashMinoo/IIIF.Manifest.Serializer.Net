using IIIF.Manifests.Serializer.Attributes;
using IIIF.Manifests.Serializer.Shared;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Properties;

[PresentationAPI("2.0")]
public sealed class Rendering : LabeledLink<Rendering>
{
    public const string LabelJName = "label";

    /// <summary>
    ///     Parameterless constructor for materialization by EF Core (or other reflection-based ORMs) - not for
    ///     application code, which should always go through the other constructor overloads.
    /// </summary>
    private Rendering()
    {
    }

    public Rendering(string id, string label) : base(id)
    {
        SetElementValue(x => x.Label, label);
    }

    /// <summary>Creates a link whose label has a language, or several ones.</summary>
    [JsonConstructor]
    public Rendering(string id, IReadOnlyCollection<Label> label) : base(id)
    {
        Labels = label ?? [];
    }

    /// <summary>The text of the first label. <see cref="LabeledLink{TLink}.Labels" /> has all of them, with their languages.</summary>
    [JsonIgnore]
    public string Label
    {
        get => GetElementValue(x => x.Label)!;
        private set => SetElementValue(value);
    }

    private protected override string? FirstLabel
    {
        get => Label;
        set => Label = value ?? string.Empty;
    }
}