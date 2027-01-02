using System.Windows;
using System.Windows.Controls;

namespace IIIF.Manifests.Serializer.Editor.Wpf.Demo;

/// <summary>Asks for a text of one or more lines.</summary>
internal sealed class TextDialog : Window
{
    private readonly TextBox _text = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    public TextDialog(Window owner, string title)
    {
        (Owner, Title, Width, Height) = (owner, title, 420, 220);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var save = new Button { Content = "Add", Padding = new Thickness(16, 4, 16, 4) };
        save.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(16, 4, 16, 4), Margin = new Thickness(8, 0, 0, 0) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Children = { save, cancel } };
        DockPanel.SetDock(buttons, Dock.Bottom);
        Content = new DockPanel { Margin = new Thickness(8), Children = { buttons, _text } };
        Loaded += (_, _) => _text.Focus();
    }

    /// <summary>Returns null if the user cancels.</summary>
    public string? Ask()
    {
        return ShowDialog() == true ? _text.Text : null;
    }
}
