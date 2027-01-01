using System.ComponentModel;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     A text in one language, for two-way data binding. Each change is stored in the document at once. Call
///     <see cref="PropertyInspector.EndEdit" /> when the field loses the focus, and typing is undone in one step.
/// </summary>
public sealed class TextRow : INotifyPropertyChanged
{
    private TextList? _list;
    private string _text;
    private string? _language;

    internal TextRow(TextList list, string text, string? language)
    {
        _list = list;
        _text = text;
        _language = Normalize(language);
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    ///     The text. Lines that are typed end with <c>\n</c>. Text boxes that replace the line breaks with their own ones
    ///     don't change anything.
    /// </summary>
    public string Text
    {
        get => _text;
        set => Change(KeepLineBreaks(_text, value), _language);
    }

    /// <summary>The language, such as <c>en</c>; null if unknown or none.</summary>
    public string? Language
    {
        get => _language;
        set => Change(_text, value);
    }

    /// <summary>Sets both without storing them.</summary>
    internal void Update(string text, string? language)
    {
        language = Normalize(language);
        var textChanged = _text != text;
        var languageChanged = _language != language;
        _text = text;
        _language = language;
        if (textChanged) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
        if (languageChanged) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
    }

    /// <summary>Ignores all further changes, because the row isn't shown anymore.</summary>
    internal void Detach()
    {
        _list = null;
    }

    internal static string? Normalize(string? language)
    {
        return string.IsNullOrWhiteSpace(language) || language == "none" ? null : language;
    }

    /// <summary>
    ///     Returns the typed text, or the old one if only its line breaks differ: text boxes of Windows turn <c>\n</c> into
    ///     <c>\r</c> or <c>\r\n</c> as soon as they show it.
    /// </summary>
    internal static string KeepLineBreaks(string old, string? typed)
    {
        typed = UseLineFeeds(typed ?? "");
        return typed == UseLineFeeds(old) ? old : typed;
    }

    private static string UseLineFeeds(string text)
    {
        return text.Replace("\r\n", "\n").Replace('\r', '\n');
    }

    private void Change(string text, string? language)
    {
        if (_list is null || _list.IsUpdating || (_text == text && _language == Normalize(language))) return;

        Update(text, language);
        _list?.Store();
    }
}
