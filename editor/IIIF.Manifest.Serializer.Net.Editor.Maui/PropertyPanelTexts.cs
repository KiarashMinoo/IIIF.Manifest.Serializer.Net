namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>
///     The texts of a <see cref="PropertyPanel" />, for translating them.
/// </summary>
public sealed record PropertyPanelTexts
{
    /// <summary>Shown while nothing is selected, or nothing with properties.</summary>
    public string NothingSelected { get; init; } = "Select something to see its properties.";

    /// <summary>Heading for a collection.</summary>
    public string Collection { get; init; } = "Collection";

    /// <summary>Heading for a manifest.</summary>
    public string Manifest { get; init; } = "Manifest";

    /// <summary>Heading for a canvas.</summary>
    public string Canvas { get; init; } = "Canvas";

    /// <summary>Heading for a range.</summary>
    public string Range { get; init; } = "Range";

    /// <summary>Heading of the label.</summary>
    public string Label { get; init; } = "Label";

    /// <summary>Heading of the summary.</summary>
    public string Summary { get; init; } = "Summary";

    /// <summary>Heading of the metadata.</summary>
    public string Metadata { get; init; } = "Metadata";

    /// <summary>In an empty label field of a metadata entry.</summary>
    public string MetadataLabel { get; init; } = "Name";

    /// <summary>In an empty value field of a metadata entry.</summary>
    public string MetadataValue { get; init; } = "Value";

    /// <summary>Heading for the label of the required statement.</summary>
    public string RequiredStatementLabel { get; init; } = "Required statement: label";

    /// <summary>Heading for the text of the required statement.</summary>
    public string RequiredStatementValue { get; init; } = "Required statement: text";

    /// <summary>Heading of the rights statement or license.</summary>
    public string Rights { get; init; } = "Rights";

    /// <summary>Heading of the behaviors.</summary>
    public string Behaviors { get; init; } = "Behavior";

    /// <summary>In an empty language field. There is little space.</summary>
    public string Language { get; init; } = "Lang.";

    /// <summary>Adds a text, a value, or a metadata entry. Followed by the heading for screen readers.</summary>
    public string Add { get; init; } = "Add";

    /// <summary>Removes a row.</summary>
    public string Remove { get; init; } = "Remove";

    /// <summary>Moves a metadata entry up.</summary>
    public string MoveUp { get; init; } = "Move up";

    /// <summary>Moves a metadata entry down.</summary>
    public string MoveDown { get; init; } = "Move down";
}
