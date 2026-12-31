namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     A document from <see cref="ContentAuthenticator.GetDocumentAsync(string, CancellationToken)" />.
/// </summary>
/// <param name="Content">The JSON, possibly that of a lesser version; null if access is denied.</param>
/// <param name="Access">Whether the user may see what the document describes.</param>
public sealed record ProtectedDocument(string? Content, ContentAccess Access)
{
    /// <summary>Whether access can change, by signing in or out.</summary>
    internal bool IsProtected { get; init; }
}
