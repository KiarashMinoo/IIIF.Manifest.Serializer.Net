using IIIF.Manifests.Serializer.Shared.ValuableItem;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Properties;

/// <summary>
///     A single label value, optionally language-tagged (cookbook recipes 0006/0010/0011 and many
///     others carry a label in more than one language, e.g. <c>{"en":["..."],"fr":["..."]}</c>).
///     In 3.0, IiifSerializer groups the labels by <see cref="Language" /> in a language map. In 2.x,
///     <see cref="ValuableItemJsonConverter{Label}" /> writes an object with <c>@value</c> and <c>@language</c>.
/// </summary>
[JsonConverter(typeof(ValuableItemJsonConverter<Label>))]
public sealed class Label : ValuableItem<Label>, ILanguageTagged
{
    /// <summary>
    ///     Parameterless constructor for materialization by EF Core (or other reflection-based ORMs) - not for
    ///     application code, which should always go through the other constructor overloads.
    /// </summary>
    private Label()
    {
    }

    public Label(string value) : base(value)
    {
    }

    public Label(string value, string language) : this(value)
    {
        Language = language;
    }

    public string? Language
    {
        get => GetElementValue(x => x.Language);
        private set => SetElementValue(value);
    }

    public Label SetLanguage(string language)
    {
        Language = language;
        return this;
    }

    void ILanguageTagged.ApplyLanguage(string language)
    {
        Language = language;
    }
}