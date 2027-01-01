namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     A way to sign in, as shown to the user.
/// </summary>
internal sealed record PromptItem(string Heading, string Note, string ButtonText, AccessPrompt Prompt)
{
    /// <summary>Lists what the user can do about the restricted images. The pages of a book usually share one login, which is listed once.</summary>
    /// <param name="images">The images the user can't see.</param>
    /// <param name="signInText">Text of the button if the server has none.</param>
    public static IReadOnlyList<PromptItem> Create(IEnumerable<RestrictedImage> images, string signInText)
    {
        return images.SelectMany(x => x.Access.Prompts)
            .Select(x => new PromptItem(
                FirstOf(LabelText.Get(x.Heading), LabelText.Get(x.Label)),
                LabelText.Get(x.Note),
                FirstOf(LabelText.Get(x.ConfirmLabel), signInText),
                x))
            .DistinctBy(x => (x.Heading, x.Note, x.ButtonText))
            .ToList();
    }

    private static string FirstOf(string text, string alternative)
    {
        return text.Length > 0 ? text : alternative;
    }
}
