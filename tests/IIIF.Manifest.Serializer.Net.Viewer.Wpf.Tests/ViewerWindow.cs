using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IIIF.Manifests.Serializer.Viewer.Wpf.Tests;

/// <summary>
///     Shows a viewer in a real window, outside the screen.
/// </summary>
internal sealed class ViewerWindow : IDisposable
{
    private readonly Window _window;

    private ViewerWindow(IiifManifestViewer viewer, object content)
    {
        Viewer = viewer;
        _window = new Window
        {
            Content = content, Width = 400, Height = 300, Left = -5000, Top = -5000, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            ShowActivated = false, ShowInTaskbar = false
        };
    }

    public IiifManifestViewer Viewer { get; }

    /// <summary>Device pixels per unit of WPF.</summary>
    public double Dpi => VisualTreeHelper.GetDpi(_window).DpiScaleX;

    /// <summary>Opens the window and waits until the viewer has loaded everything.</summary>
    /// <param name="viewer">The viewer to test.</param>
    /// <param name="content">What contains the viewer, if it isn't the only content of the window.</param>
    public static async Task<ViewerWindow> ShowAsync(IiifManifestViewer viewer, object? content = null)
    {
        var window = new ViewerWindow(viewer, content ?? viewer);
        window._window.Show();
        await window.WaitUntilIdleAsync();
        return window;
    }

    public async Task WaitUntilIdleAsync()
    {
        await _window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        await WpfThread.WaitUntilAsync(() => Viewer.IsIdle, "everything is loaded");
        await _window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    public void SetContent(object? content)
    {
        _window.Content = content;
    }

    public void Press(Key key)
    {
        Viewer.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(_window)!, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
    }

    /// <summary>Returns the color at a position given as a fraction of the size.</summary>
    public Color GetColor(double x, double y)
    {
        var bitmap = new RenderTargetBitmap((int)(_window.ActualWidth * Dpi), (int)(_window.ActualHeight * Dpi), 96 * Dpi, 96 * Dpi, PixelFormats.Pbgra32);
        bitmap.Render(_window);
        var pixel = new byte[4];
        bitmap.CopyPixels(new Int32Rect((int)(bitmap.PixelWidth * x), (int)(bitmap.PixelHeight * y), 1, 1), pixel, 4, 0);
        return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
    }

    public void Dispose()
    {
        _window.Close();
    }
}
