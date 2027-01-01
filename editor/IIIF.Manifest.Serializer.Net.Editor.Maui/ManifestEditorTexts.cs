namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>
///     The texts of a <see cref="ManifestEditor" />, for translating them.
/// </summary>
public sealed record ManifestEditorTexts
{
    /// <summary>Tab with the images.</summary>
    public string Canvas { get; init; } = "Canvas";

    /// <summary>Tab with the tree of the document.</summary>
    public string Structure { get; init; } = "Structure";

    /// <summary>Tab with <see cref="ManifestEditor.Inspector" />.</summary>
    public string Inspector { get; init; } = "Properties";
}
