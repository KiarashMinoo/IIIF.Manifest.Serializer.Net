using IIIF.Manifests.Serializer.Attributes;
using IIIF.Manifests.Serializer.Shared;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Properties;

[PresentationAPI("2.0")]
public sealed class Homepage : LabeledLink<Homepage>
{
    public const string LabelJName = "label";

    /// <summary>
    ///     Parameterless constructor for materialization by EF Core (or other reflection-based ORMs) - not for
    ///     application code, which should always go through the other constructor overloads.
    /// </summary>
    private Homepage()
    {
    }

    [JsonConstructor]
    public Homepage(string id) : base(id)
    {
    }

    public Homepage(string id, string label) : base(id)
    {
        Label = label;
    }

    /// <summary>The text of the first label. <see cref="LabeledLink{TLink}.Labels" /> has all of them, with their languages.</summary>
    [JsonIgnore]
    public string? Label
    {
        get => GetElementValue(x => x.Label);
        private set => SetElementValue(value);
    }

    private protected override string? FirstLabel
    {
        get => Label;
        set => Label = value;
    }
}