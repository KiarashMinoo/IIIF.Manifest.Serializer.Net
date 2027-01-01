namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>
///     The texts of an <see cref="EditorToolbar" />, for translating them. Those of buttons with an icon are shown as
///     tooltips and read out by screen readers.
/// </summary>
public sealed record EditorToolbarTexts
{
    /// <summary>Takes back the last change.</summary>
    public string Undo { get; init; } = "Undo";

    /// <summary>Repeats what was taken back.</summary>
    public string Redo { get; init; } = "Redo";

    /// <summary>Adds an image.</summary>
    public string AddImage { get; init; } = "Add image";

    /// <summary>Checks the document.</summary>
    public string Validate { get; init; } = "Check";

    /// <summary>Exports the document.</summary>
    public string Export { get; init; } = "Export";

    /// <summary>Saves the document. Shown on the button.</summary>
    public string Save { get; init; } = "Save";

    /// <summary>Opens the menu with the remaining commands, and is its title.</summary>
    public string More { get; init; } = "More";

    /// <summary>Closes the menu.</summary>
    public string Cancel { get; init; } = "Cancel";
}
