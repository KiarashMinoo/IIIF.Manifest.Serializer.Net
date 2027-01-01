using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Validation;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     A finding of the validator, with the resource it is about instead of a path.
/// </summary>
/// <param name="Resource">The resource, e.g. to select it.</param>
/// <param name="Property">
///     Its property as named in the JSON, such as <c>label</c> or <c>requiredStatement.value</c>; null if it is about the
///     resource as a whole.
/// </param>
/// <param name="Error">What the validator reported. Its path was right when the document was checked.</param>
public sealed record ValidationIssue(IBaseItem Resource, string? Property, IiifValidationError Error)
{
    /// <summary>How serious it is. Only errors make a document invalid.</summary>
    public IiifValidationSeverity Severity => Error.Severity;

    /// <summary>The description, in English. To translate it, use <see cref="IiifValidationError.RuleId" />.</summary>
    public string Message => Error.Message;
}
