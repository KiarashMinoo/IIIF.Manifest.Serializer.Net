namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     The texts of a <see cref="ViewerToolbar" />, for translating them. Those of buttons are shown as tooltips and read out
///     by screen readers.
/// </summary>
public sealed record ViewerToolbarTexts
{
    /// <summary>Shows the table of contents.</summary>
    public string ShowContents { get; init; } = "Show contents";

    /// <summary>Hides the table of contents.</summary>
    public string HideContents { get; init; } = "Hide contents";

    /// <summary>Goes to the previous page.</summary>
    public string Previous { get; init; } = "Previous page";

    /// <summary>Goes to the next page.</summary>
    public string Next { get; init; } = "Next page";

    /// <summary>The position in the manifest, with {0} for the number of the page and {1} for the number of pages.</summary>
    public string Page { get; init; } = "{0} / {1}";

    /// <summary>Zooms out.</summary>
    public string ZoomOut { get; init; } = "Zoom out";

    /// <summary>Zooms in.</summary>
    public string ZoomIn { get; init; } = "Zoom in";

    /// <summary>Shows the whole page.</summary>
    public string FitToView { get; init; } = "Fit whole page";
}
