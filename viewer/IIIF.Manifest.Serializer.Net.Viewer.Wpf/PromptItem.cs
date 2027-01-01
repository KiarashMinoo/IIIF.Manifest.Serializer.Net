namespace IIIF.Manifests.Serializer.Viewer.Wpf;

/// <summary>
///     A way to sign in, as shown to the user.
/// </summary>
internal sealed record PromptItem(string Heading, string Note, string ButtonText, AccessPrompt Prompt)
{
    /// <summary>Lists what the user can do about the restricted images. The pages of a book usually share one login, which is listed once.</summary>
    public static IReadOnlyList<PromptItem> Create(IEnumerable<RestrictedImage> images, ViewerTexts texts)
    {
        return images.SelectMany(x => x.Access.Prompts)
            .Select(x => new PromptItem(
                FirstOf(LabelText.Get(x.Heading), LabelText.Get(x.Label)),
                LabelText.Get(x.Note),
                FirstOf(LabelText.Get(x.ConfirmLabel), texts.SignIn),
                x))
            .DistinctBy(x => (x.Heading, x.Note, x.ButtonText))
            .ToList();
    }

    private static string FirstOf(string text, string alternative)
    {
        return text.Length > 0 ? text : alternative;
    }
}
