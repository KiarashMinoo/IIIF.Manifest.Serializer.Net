namespace IIIF.Manifests.Serializer.Mcp;

internal static class Text
{
    public static string Shorten(string text, int length)
    {
        return text.Length <= length ? text : text[..SafeCut(text, length)] + "…";
    }

    /// <summary>Moves a cut so that it doesn't split a character that takes two units.</summary>
    public static int SafeCut(string text, int index)
    {
        return index > 0 && index < text.Length && char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]) ? index - 1 : index;
    }
}
