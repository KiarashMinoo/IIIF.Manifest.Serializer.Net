using System.Windows;
using System.Windows.Controls;

namespace IIIF.Manifests.Serializer.Editor.Wpf;

/// <summary>The rows of a <see cref="TextList" />, which is its data context. Its template is in the property panel.</summary>
internal sealed class FieldList : ItemsControl
{
    public static readonly DependencyProperty HeadingProperty = DependencyProperty.Register(nameof(Heading), typeof(string), typeof(FieldList), new PropertyMetadata(""));

    public FieldList()
    {
        Focusable = false;
    }

    /// <summary>What the texts are, for empty fields and for screen readers.</summary>
    public string Heading
    {
        get => (string)GetValue(HeadingProperty);
        set => SetValue(HeadingProperty, value);
    }

    /// <summary>Whether Enter starts a new line. Texts that have several lines are always shown with all of them.</summary>
    public bool IsMultiline { get; set; }
}
