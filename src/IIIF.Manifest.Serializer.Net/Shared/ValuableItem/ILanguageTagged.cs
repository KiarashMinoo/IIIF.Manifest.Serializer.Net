namespace IIIF.Manifests.Serializer.Shared.ValuableItem;

/// <summary>
///     A text that can have a language. In 2.x JSON, it is then an object with <c>@value</c> and <c>@language</c> instead
///     of a string.
/// </summary>
internal interface ILanguageTagged
{
    public const string ValueJName = "@value";
    public const string LanguageJName = "@language";

    string? Language { get; }

    void ApplyLanguage(string language);
}
