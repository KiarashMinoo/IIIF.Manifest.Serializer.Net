using System.Globalization;
using System.Windows.Data;

namespace IIIF.Manifests.Serializer.Editor.Wpf;

/// <summary>
///     Gives a text box the line breaks it uses itself. It would otherwise get a different text back while the user is typing,
///     and move the caret. <see cref="TextRow.Text" /> turns them back.
/// </summary>
internal sealed class LineBreakConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return ((string?)value ?? "").ReplaceLineEndings("\r\n");
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value;
    }
}
