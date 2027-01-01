namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>
///     The texts of a <see cref="ManifestEditor" />, for translating them. Messages of the validator and of exceptions are in
///     the language they come in.
/// </summary>
public sealed record ManifestEditorTexts
{
    /// <summary>Tab with the images.</summary>
    public string Canvas { get; init; } = "Canvas";

    /// <summary>Tab with the tree of the document.</summary>
    public string Structure { get; init; } = "Structure";

    /// <summary>Tab with <see cref="ManifestEditor.Inspector" />, or with the issues.</summary>
    public string Inspector { get; init; } = "Properties";

    /// <summary>Title of the list of issues, followed by their number.</summary>
    public string Issues { get; init; } = "Issues";

    /// <summary>Title of the list of issues when there are none.</summary>
    public string NoIssues { get; init; } = "No issues found";

    /// <summary>Title of the questions for adding an image.</summary>
    public string AddImage { get; init; } = "Add image";

    /// <summary>Picks an image from the photo library.</summary>
    public string FromPhotos { get; init; } = "Photo library";

    /// <summary>Picks an image file.</summary>
    public string FromFile { get; init; } = "File";

    /// <summary>Adds an image of an IIIF image service.</summary>
    public string FromService { get; init; } = "IIIF image service";

    /// <summary>Asks for the address of an image service.</summary>
    public string ServiceUrl { get; init; } = "Address of the image service or its info.json:";

    /// <summary>Asks where a picked file will be, when there is no <see cref="ManifestEditor.ImageUploader" />.</summary>
    public string FileUrl { get; init; } = "The file isn't uploaded. At which address will it be published?";

    /// <summary>The user entered something that isn't an http or https address.</summary>
    public string InvalidUrl { get; init; } = "Enter an address that starts with https:// or http://.";

    /// <summary>Title of the message when adding an image has failed.</summary>
    public string AddImageFailed { get; init; } = "The image couldn't be added";

    /// <summary>Title of the message when saving has failed.</summary>
    public string SaveFailed { get; init; } = "The document couldn't be saved";

    /// <summary>Title of the dialog for exporting.</summary>
    public string Export { get; init; } = "Export";

    /// <summary>Title of the message when exporting has failed.</summary>
    public string ExportFailed { get; init; } = "The document couldn't be exported";

    /// <summary>Confirms an entered address.</summary>
    public string Accept { get; init; } = "OK";

    /// <summary>Closes a question without an answer.</summary>
    public string Cancel { get; init; } = "Cancel";

    /// <summary>Closes a message or the list of issues.</summary>
    public string Close { get; init; } = "Close";
}
