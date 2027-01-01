using System.Globalization;
using System.Windows.Data;

namespace IIIF.Manifests.Serializer.Editor.Wpf;

/// <summary>Joins what a button does and what it does it with. WPF ignores the format of a binding for tooltips.</summary>
internal sealed class JoinConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        return string.Join(": ", values.OfType<string>());
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
