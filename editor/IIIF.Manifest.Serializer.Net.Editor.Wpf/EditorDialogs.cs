using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace IIIF.Manifests.Serializer.Editor.Wpf;

/// <summary>What an editor asks the user. Replaced by tests, which would wait for an answer forever.</summary>
/// <param name="owner">An element of the window that shows the questions.</param>
internal class EditorDialogs(FrameworkElement owner)
{
    /// <summary>Shows a menu, and returns the selected entry, or null if there is none.</summary>
    public virtual Task<string?> ChooseAsync(string[] entries)
    {
        var result = new TaskCompletionSource<string?>();
        var menu = new ContextMenu { PlacementTarget = owner, Placement = PlacementMode.MousePoint };
        if (InputManager.Current.MostRecentInputDevice is KeyboardDevice && Keyboard.FocusedElement is UIElement focused)
            (menu.PlacementTarget, menu.Placement) = (focused, PlacementMode.Bottom);
        foreach (var entry in entries)
        {
            var item = new MenuItem { Header = entry };
            item.Click += (_, _) => result.TrySetResult(entry);
            menu.Items.Add(item);
        }

        // The click is raised after the menu has closed.
        menu.Closed += (_, _) => menu.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => result.TrySetResult(null));
        menu.IsOpen = true;
        return result.Task;
    }

    /// <summary>Returns null if the user cancels.</summary>
    public virtual string? AskForUrl(string title, string message, string accept, string cancel)
    {
        var box = new TextBox { Text = "https://", MinWidth = 400, Margin = new Thickness(0, 8, 0, 16) };
        var label = new Label { Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap }, Target = box, Padding = new Thickness(0) };
        var ok = new Button { Content = accept, IsDefault = true, MinWidth = 80, Padding = new Thickness(8, 2, 8, 2) };
        var window = new Window
        {
            Title = title, Owner = Window.GetWindow(owner), FlowDirection = owner.FlowDirection, SizeToContent = SizeToContent.WidthAndHeight, MaxWidth = 600, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Children =
                {
                    label, box,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                        Children = { ok, new Button { Content = cancel, IsCancel = true, MinWidth = 80, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(8, 0, 0, 0) } }
                    }
                }
            }
        };
        ok.Click += (_, _) => window.DialogResult = true;
        window.Loaded += (_, _) =>
        {
            box.Focus();
            box.CaretIndex = box.Text.Length;
        };
        return window.ShowDialog() == true ? box.Text : null;
    }

    public virtual void ShowError(string title, string message)
    {
        if (Window.GetWindow(owner) is { } window) MessageBox.Show(window, message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        else MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error);
    }

    /// <summary>Returns null if the user cancels.</summary>
    public virtual async Task<ImageFile?> PickFileAsync(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = $"{filter}|*.jpg;*.jpeg;*.png;*.gif;*.webp;*.tif;*.tiff" };
        return dialog.ShowDialog(Window.GetWindow(owner)) == true ? new ImageFile(Path.GetFileName(dialog.FileName), await File.ReadAllBytesAsync(dialog.FileName)) : null;
    }

    /// <summary>Lets the user choose where to write a file.</summary>
    public virtual async Task ExportAsync(string title, string fileName, string content)
    {
        var dialog = new SaveFileDialog { Title = title, FileName = fileName, DefaultExt = ".json", Filter = "JSON|*.json" };
        if (dialog.ShowDialog(Window.GetWindow(owner)) == true) await File.WriteAllTextAsync(dialog.FileName, content, new UTF8Encoding(false));
    }
}
