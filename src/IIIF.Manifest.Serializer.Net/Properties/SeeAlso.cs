using IIIF.Manifests.Serializer.Attributes;
using IIIF.Manifests.Serializer.Shared;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Properties;

[PresentationAPI("2.0")]
public sealed class SeeAlso : LabeledLink<SeeAlso>
{
    public const string ProfileJName = "profile";
    public const string LabelJName = "label";

    /// <summary>
    ///     Parameterless constructor for materialization by EF Core (or other reflection-based ORMs) - not for
    ///     application code, which should always go through the other constructor overloads.
    /// </summary>
    private SeeAlso()
    {
    }

    [JsonConstructor]
    public SeeAlso(string id) : base(id)
    {
    }

    [JsonProperty(ProfileJName)]
    public string? Profile
    {
        get => GetElementValue(x => x.Profile);
        private set => SetElementValue(value);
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

    public SeeAlso SetProfile(string profile)
    {
        Profile = profile;
        return this;
    }

    /// <summary>Replaces the label, in all its languages, with a text without a language.</summary>
    public SeeAlso SetLabel(string label)
    {
        return SetLabels(string.IsNullOrEmpty(label) ? [] : [new Label(label)]);
    }

    /// <summary>
    ///     Publicly exposes the (otherwise <c>internal</c>) resource type - <c>seeAlso</c> entries
    ///     commonly carry a specific type like <c>Dataset</c> (cookbook recipes 0053/0068/0234),
    ///     unlike Rendering/Homepage which the SDK defaults to <c>Text</c>.
    /// </summary>
    public new SeeAlso SetType(string type)
    {
        base.SetType(type);
        return this;
    }
}