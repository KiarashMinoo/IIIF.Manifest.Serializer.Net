using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace IIIF.Manifests.Serializer.Viewer.Wpf;

/// <summary>
///     A browser window with a single page and its address, so that users see where they enter their password.
/// </summary>
internal sealed class SignInWindow : Window
{
    private readonly WebView2 _view = new();
    private readonly TextBox _address = new() { IsReadOnly = true, Padding = new Thickness(6), BorderThickness = new Thickness(0), FlowDirection = FlowDirection.LeftToRight };
    private readonly TaskCompletionSource<bool> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public SignInWindow()
    {
        Width = 800;
        Height = 700;
        ShowInTaskbar = false;

        var panel = new DockPanel();
        DockPanel.SetDock(_address, Dock.Top);
        panel.Children.Add(_address);
        panel.Children.Add(_view);
        Content = panel;

        Closed += (_, _) =>
        {
            Browser = null;
            _view.Dispose();
            _closed.TrySetResult(true);
        };
    }

    /// <summary>The browser once it has started; null before that, and after the window was closed.</summary>
    public CoreWebView2? Browser { get; private set; }

    /// <summary>Shows a page and completes when the window is closed.</summary>
    /// <param name="environment">The browser to use.</param>
    /// <param name="url">The page, to show its address from the beginning.</param>
    /// <param name="navigate">Opens the page in <see cref="Browser" />.</param>
    /// <param name="cancellationToken">Closes the window.</param>
    public async Task ShowAsync(CoreWebView2Environment environment, string url, Func<Task> navigate, CancellationToken cancellationToken)
    {
        WindowStartupLocation = Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        _address.Text = url;
        Title = new Uri(url).Host;
        Show();

        await using var registration = cancellationToken.Register(() => Dispatcher.BeginInvoke(Close));
        try
        {
            var starting = _view.EnsureCoreWebView2Async(environment);
            if (await Task.WhenAny(starting, _closed.Task) == starting)
            {
                await starting;
                Browser = _view.CoreWebView2;
                SetUp(Browser);
                await navigate();
                await _closed.Task;
            }
        }
        catch
        {
            Close();
            throw;
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private void SetUp(CoreWebView2 browser)
    {
        browser.Settings.AreHostObjectsAllowed = false;
        browser.Settings.IsWebMessageEnabled = false;
        browser.WindowCloseRequested += (_, _) => Close();
        browser.SourceChanged += (_, _) => _address.Text = browser.Source;
        browser.DocumentTitleChanged += (_, _) => Title = browser.DocumentTitle;
    }
}
