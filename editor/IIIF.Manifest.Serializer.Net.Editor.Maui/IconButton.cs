using Path = Microsoft.Maui.Controls.Shapes.Path;

namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>
///     A button with an icon drawn from path data, so that no font has to be registered. The icon lies above a real
///     button, which handles the keyboard, screen readers, and the command.
/// </summary>
internal sealed class IconButton : Grid
{
    private static readonly PathGeometryConverter Converter = new();

    private readonly Path _icon;

    public IconButton(string data, double thickness = 2)
    {
        WidthRequest = HeightRequest = 48;
        _icon = new Path
        {
            Data = (Geometry)Converter.ConvertFromInvariantString(data)!,
            StrokeThickness = thickness,
            StrokeLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            WidthRequest = 24,
            HeightRequest = 24,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            InputTransparent = true
        };
        _icon.SetAppTheme<Brush>(Shape.StrokeProperty, new SolidColorBrush(Color.FromArgb("#1F1F1F")), new SolidColorBrush(Color.FromArgb("#E3E3E3")));
        AutomationProperties.SetIsInAccessibleTree(_icon, false);

        Button = new Button { BackgroundColor = Colors.Transparent, BorderWidth = 0, CornerRadius = 24, Padding = 0 };
        Button.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsEnabled)) _icon.Opacity = Button.IsEnabled ? 1 : 0.38;
        };
        Add(Button);
        Add(_icon);
    }

    public Button Button { get; }

    public double IconOpacity => _icon.Opacity;

    public void SetText(string text)
    {
        SemanticProperties.SetDescription(Button, text);
        ToolTipProperties.SetText(Button, text);
    }
}
