namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     A modal page with a browser and its address, so that users see where they enter their password.
/// </summary>
internal sealed class SignInPage : ContentPage
{
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private INavigation? _navigation;
    private Window? _window;

    public SignInPage(string closeText)
    {
        CloseButton = new Button { Text = closeText };
        CloseButton.Clicked += (_, _) => Close();
        Address.SetAppThemeColor(Label.TextColorProperty, Colors.Black, Colors.White);
        this.SetAppThemeColor(BackgroundColorProperty, Colors.White, Color.FromArgb("#202020"));
        // MAUI would delete the cookies of the browser if the Cookies property of the view were set.
        Browser.Navigated += (_, e) => Address.Text = e.Url;

        var bar = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], Padding = 8, ColumnSpacing = 8 };
        bar.Add(Address);
        bar.Add(CloseButton, 1);
        var content = new Grid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)] };
        content.Add(bar);
        content.Add(Browser, 0, 1);
        Content = content;
    }

    public Label Address { get; } = new() { VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation, FlowDirection = FlowDirection.LeftToRight };

    public Button CloseButton { get; }

    public WebView Browser { get; } = new();

    /// <summary>Shows a page and completes when it is closed.</summary>
    /// <param name="navigation">Where to show it.</param>
    /// <param name="url">The page, to show its address from the beginning.</param>
    /// <param name="open">Opens the page in a view, and gets a method to call when a script closes the window.</param>
    /// <param name="cancellationToken">Closes the page.</param>
    public async Task ShowAsync(INavigation navigation, string url, Func<WebView, string, Action, Task> open, CancellationToken cancellationToken)
    {
        _navigation = navigation;
        Address.Text = url;
        await navigation.PushModalAsync(this);
        // Users can also leave with the back button of the system.
        _window = Window;
        if (_window is not null) _window.ModalPopped += OnModalPopped;

        await using var registration = cancellationToken.Register(() => Dispatcher.Dispatch(Close));
        try
        {
            await open(Browser, url, () => Dispatcher.Dispatch(Close));
            await _closed.Task;
        }
        catch
        {
            Close();
            throw;
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private async void Close()
    {
        if (_closed.Task.IsCompleted) return;

        try
        {
            if (_navigation!.ModalStack.Contains(this)) await _navigation.PopModalAsync();
        }
        finally
        {
            OnClosed();
        }
    }

    private void OnModalPopped(object? sender, ModalPoppedEventArgs e)
    {
        if (e.Modal == this) OnClosed();
    }

    private void OnClosed()
    {
        if (_window is not null) _window.ModalPopped -= OnModalPopped;
        _window = null;
        _closed.TrySetResult();
    }
}
