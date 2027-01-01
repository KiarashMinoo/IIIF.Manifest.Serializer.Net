namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>Colors for light and dark. The defaults of the controls assume the styles of the application template.</summary>
internal static class Theme
{
    public static readonly Color LightText = Color.FromArgb("#1F1F1F");
    public static readonly Color DarkText = Color.FromArgb("#E3E3E3");

    public static void SetText(Label label)
    {
        label.SetAppThemeColor(Label.TextColorProperty, LightText, DarkText);
    }

    public static void SetText(InputView field)
    {
        field.SetAppThemeColor(InputView.TextColorProperty, LightText, DarkText);
        field.SetAppThemeColor(InputView.PlaceholderColorProperty, Color.FromArgb("#5E5E5E"), Color.FromArgb("#A8A8A8"));
    }
}
