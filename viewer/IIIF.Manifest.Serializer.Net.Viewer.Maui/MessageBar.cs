namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     The bar below the images with the texts of the server, sign-in buttons, and errors. Hidden when there is nothing to
///     say.
/// </summary>
internal sealed class MessageBar : Border
{
    private readonly Label _access = CreateLabel();
    private readonly VerticalStackLayout _prompts = new() { Spacing = 6 };
    private readonly Label _signInError = CreateLabel();
    private readonly Label _loadError = CreateLabel();
    private readonly Button _retry = new() { HorizontalOptions = LayoutOptions.Start };

    public MessageBar()
    {
        _retry.Clicked += (_, _) => RetryRequested?.Invoke(this, EventArgs.Empty);
        IsVisible = false;
        VerticalOptions = LayoutOptions.End;
        MaximumHeightRequest = 300;
        StrokeThickness = 0;
        Padding = 12;
        this.SetAppThemeColor(BackgroundColorProperty, Colors.White, Color.FromArgb("#202020"));
        Content = new ScrollView { Content = new VerticalStackLayout { Spacing = 6, Children = { _access, _prompts, _signInError, _loadError, _retry } } };
    }

    public event EventHandler<PromptItem>? SignInRequested;

    public event EventHandler? RetryRequested;

    public string SignInError
    {
        get => _signInError.Text ?? string.Empty;
        set => SetText(_signInError, value);
    }

    public bool CanSignIn
    {
        set => _prompts.IsEnabled = value;
    }

    public string AccessText => _access.Text ?? string.Empty;

    public IEnumerable<Button> SignInButtons => _prompts.Children.OfType<Button>();

    public Button RetryButton => _retry;

    public void Update(IReadOnlyList<RestrictedImage> restricted, Exception? loadError, ViewerTexts texts, bool isAllowed)
    {
        var prompts = PromptItem.Create(restricted, texts.SignIn);
        SetText(_access, string.Join(Environment.NewLine, restricted
            .Select(x => Join(LabelText.Get(x.Access.Heading), LabelText.Get(x.Access.Note)))
            .Select(x => x.Length == 0 && prompts.Count == 0 ? texts.Restricted : x)
            .Where(x => x.Length > 0)
            .Distinct()));

        _prompts.Clear();
        foreach (var prompt in prompts) AddPrompt(prompt);

        SetText(_loadError, loadError is null ? string.Empty : texts.LoadFailed);
        _retry.Text = texts.Retry;
        _retry.IsVisible = loadError is not null;
        IsVisible = isAllowed && (restricted.Count > 0 || loadError is not null);
    }

    public static string Join(params string[] texts)
    {
        return string.Join(Environment.NewLine, texts.Where(x => x.Length > 0));
    }

    private void AddPrompt(PromptItem prompt)
    {
        var heading = CreateLabel();
        heading.FontAttributes = FontAttributes.Bold;
        SetText(heading, prompt.Heading);
        var note = CreateLabel();
        SetText(note, prompt.Note);
        var button = new Button { Text = prompt.ButtonText, HorizontalOptions = LayoutOptions.Start };
        button.Clicked += (_, _) => SignInRequested?.Invoke(this, prompt);

        _prompts.Add(heading);
        _prompts.Add(note);
        _prompts.Add(button);
    }

    private static Label CreateLabel()
    {
        var label = new Label { IsVisible = false };
        label.SetAppThemeColor(Label.TextColorProperty, Colors.Black, Colors.White);
        return label;
    }

    // Hides texts the server hasn't given.
    private static void SetText(Label label, string text)
    {
        label.Text = text;
        label.IsVisible = text.Length > 0;
    }
}
