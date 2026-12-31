using IIIF.Manifests.Serializer.Properties;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     A way for the user to get access, e.g. to log in at an institution or to accept terms of use. Show it with a
///     button that calls <see cref="ContentAuthenticator.SignInAsync" />.
/// </summary>
/// <remarks>Auth 1.0 texts may contain HTML from an unknown source, so don't insert them into a page unchecked.</remarks>
public sealed record AccessPrompt
{
    internal AccessPrompt(AccessService service)
    {
        Service = service;
    }

    /// <summary>Names the institution, for choosing between several prompts.</summary>
    public IReadOnlyCollection<Label> Label => Service.Label;

    /// <summary>Heading. If there is one, it must be shown before signing in.</summary>
    public IReadOnlyCollection<Label> Heading => Service.Heading;

    /// <summary>Explanation, e.g. the terms of use. If there is one, it must be shown before signing in.</summary>
    public IReadOnlyCollection<Label> Note => Service.Note;

    /// <summary>Text of the button; empty if the application should choose one.</summary>
    public IReadOnlyCollection<Label> ConfirmLabel => Service.ConfirmLabel;

    internal AccessService Service { get; }
}
