namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     The texts an <see cref="IiifManifestViewer" /> shows by itself, for translating them. All other texts come from
///     the servers.
/// </summary>
public sealed record ViewerTexts
{
    /// <summary>Button for signing in, unless the server has a text for it.</summary>
    public string SignIn { get; init; } = "Sign in";

    /// <summary>Shown when signing in didn't work and the server didn't say why.</summary>
    public string SignInFailed { get; init; } = "Signing in didn't work.";

    /// <summary>Shown when the user can't see an image and the server didn't say why.</summary>
    public string Restricted { get; init; } = "You don't have access to this image.";

    /// <summary>Shown when images couldn't be loaded.</summary>
    public string LoadFailed { get; init; } = "Some images couldn't be loaded.";

    /// <summary>Button for loading failed images again.</summary>
    public string Retry { get; init; } = "Try again";
}
