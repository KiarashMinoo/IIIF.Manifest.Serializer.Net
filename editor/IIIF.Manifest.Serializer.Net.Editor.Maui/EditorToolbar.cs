using System.Windows.Input;

namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>
///     Shows the commands of an editor around its <see cref="Body" />. In narrow windows, such as on phones, they float
///     above the body: <see cref="SaveCommand" /> at the top, the others at the bottom, and the less common ones in a
///     menu. In wider ones, they are all in a bar above the body.
/// </summary>
/// <remarks>Buttons whose command isn't set are hidden, and those whose command can't be executed are disabled.</remarks>
[ContentProperty(nameof(Body))]
public sealed class EditorToolbar : ContentView
{
    /// <summary>The width from which on the bar is above the body, the limit that Material Design uses for phones.</summary>
    internal const double WideFrom = 600;

    /// <summary>Identifies <see cref="Body" />.</summary>
    public static readonly BindableProperty BodyProperty = BindableProperty.Create(
        nameof(Body), typeof(View), typeof(EditorToolbar), propertyChanged: (b, old, value) => ((EditorToolbar)b).OnBodyChanged((View?)old, (View?)value));

    /// <summary>Identifies <see cref="UndoCommand" />.</summary>
    public static readonly BindableProperty UndoCommandProperty = CreateCommand(nameof(UndoCommand));

    /// <summary>Identifies <see cref="RedoCommand" />.</summary>
    public static readonly BindableProperty RedoCommandProperty = CreateCommand(nameof(RedoCommand));

    /// <summary>Identifies <see cref="AddImageCommand" />.</summary>
    public static readonly BindableProperty AddImageCommandProperty = CreateCommand(nameof(AddImageCommand));

    /// <summary>Identifies <see cref="ValidateCommand" />.</summary>
    public static readonly BindableProperty ValidateCommandProperty = CreateCommand(nameof(ValidateCommand));

    /// <summary>Identifies <see cref="ExportCommand" />.</summary>
    public static readonly BindableProperty ExportCommandProperty = CreateCommand(nameof(ExportCommand));

    /// <summary>Identifies <see cref="SaveCommand" />.</summary>
    public static readonly BindableProperty SaveCommandProperty = CreateCommand(nameof(SaveCommand));

    /// <summary>Identifies <see cref="AccentColor" />.</summary>
    public static readonly BindableProperty AccentColorProperty = BindableProperty.Create(
        nameof(AccentColor), typeof(Color), typeof(EditorToolbar), Color.FromArgb("#0B57D0"), validateValue: (_, value) => value is not null,
        propertyChanged: (b, _, _) => ((EditorToolbar)b).Update());

    /// <summary>Identifies <see cref="Texts" />.</summary>
    public static readonly BindableProperty TextsProperty = BindableProperty.Create(
        nameof(Texts), typeof(EditorToolbarTexts), typeof(EditorToolbar), new EditorToolbarTexts(), validateValue: (_, value) => value is not null,
        propertyChanged: (b, _, _) => ((EditorToolbar)b).Update());

    private readonly Grid _layout = new() { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)] };

    public EditorToolbar()
    {
        var buttons = new HorizontalStackLayout { Spacing = 4, Children = { Undo, Redo, AddImage, Validate, Export, More } };
        Bar = new Border { Padding = 4, StrokeThickness = 0, Content = buttons };
        Bar.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#F0F4F9"), Color.FromArgb("#282A2C"));
        Save = new Button { CornerRadius = 20, HeightRequest = 40, Padding = new Thickness(20, 0), HorizontalOptions = LayoutOptions.End };
        // A button with its own colors looks the same when it is disabled.
        Save.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsEnabled)) Save.Opacity = Save.IsEnabled ? 1 : 0.5;
        };
        More.Button.Command = new Command(async () => await ShowMenuAsync());

        _layout.Add(Bar);
        _layout.Add(Save);
        Content = _layout;
        Update();
    }

    /// <summary>What is edited, e.g. a viewer. It fills the space, and the floating buttons lie above it.</summary>
    public View? Body
    {
        get => (View?)GetValue(BodyProperty);
        set => SetValue(BodyProperty, value);
    }

    /// <summary>Takes back the last change.</summary>
    public ICommand? UndoCommand
    {
        get => (ICommand?)GetValue(UndoCommandProperty);
        set => SetValue(UndoCommandProperty, value);
    }

    /// <summary>Repeats what was taken back.</summary>
    public ICommand? RedoCommand
    {
        get => (ICommand?)GetValue(RedoCommandProperty);
        set => SetValue(RedoCommandProperty, value);
    }

    /// <summary>Adds an image.</summary>
    public ICommand? AddImageCommand
    {
        get => (ICommand?)GetValue(AddImageCommandProperty);
        set => SetValue(AddImageCommandProperty, value);
    }

    /// <summary>Checks the document. In the menu of narrow windows.</summary>
    public ICommand? ValidateCommand
    {
        get => (ICommand?)GetValue(ValidateCommandProperty);
        set => SetValue(ValidateCommandProperty, value);
    }

    /// <summary>Exports the document. In the menu of narrow windows.</summary>
    public ICommand? ExportCommand
    {
        get => (ICommand?)GetValue(ExportCommandProperty);
        set => SetValue(ExportCommandProperty, value);
    }

    /// <summary>Saves the document.</summary>
    public ICommand? SaveCommand
    {
        get => (ICommand?)GetValue(SaveCommandProperty);
        set => SetValue(SaveCommandProperty, value);
    }

    /// <summary>The color of the save button. Its text is black or white, whichever is easier to read.</summary>
    public Color AccentColor
    {
        get => (Color)GetValue(AccentColorProperty);
        set => SetValue(AccentColorProperty, value);
    }

    /// <summary>The texts, for translating them.</summary>
    public EditorToolbarTexts Texts
    {
        get => (EditorToolbarTexts)GetValue(TextsProperty);
        set => SetValue(TextsProperty, value);
    }

    internal bool IsWide { get; private set; }

    internal Border Bar { get; }

    internal Button Save { get; }

    internal IconButton Undo { get; } = new("M9,14 L4,9 L9,4 M4,9 H14 A6,6 0 0 1 14,21 H11");

    internal IconButton Redo { get; } = new("M15,14 L20,9 L15,4 M20,9 H10 A6,6 0 0 0 10,21 H13");

    internal IconButton AddImage { get; } = new("M13,4 H5 A2,2 0 0 0 3,6 V18 A2,2 0 0 0 5,20 H17 A2,2 0 0 0 19,18 V12 M3,16 L8,11 L17,20 M18,2 V8 M15,5 H21");

    internal IconButton Validate { get; } = new("M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M8,12 L11,15 L16,9");

    internal IconButton Export { get; } = new("M12,15 V3 M7,8 L12,3 L17,8 M4,14 V19 A2,2 0 0 0 6,21 H18 A2,2 0 0 0 20,19 V14");

    internal IconButton More { get; } = new("M5,12 H5.01 M12,12 H12.01 M19,12 H19.01", 4);

    /// <summary>Shows the menu with a title, the text for closing it, and its entries. Replaced by tests.</summary>
    internal Func<string, string, string[], Task<string?>>? MenuPresenter { get; set; }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0 || IsWide == width >= WideFrom) return;

        IsWide = !IsWide;
        Update();
    }

    private static BindableProperty CreateCommand(string name)
    {
        return BindableProperty.Create(name, typeof(ICommand), typeof(EditorToolbar), propertyChanged: (b, _, _) => ((EditorToolbar)b).Update());
    }

    private void OnBodyChanged(View? old, View? value)
    {
        if (old is not null) _layout.Remove(old);
        if (value is null) return;

        Grid.SetRow(value, 1);
        _layout.Insert(0, value); // below the buttons
    }

    private void Update()
    {
        Set(Undo, UndoCommand, Texts.Undo);
        Set(Redo, RedoCommand, Texts.Redo);
        Set(AddImage, AddImageCommand, Texts.AddImage);
        Set(Validate, ValidateCommand, Texts.Validate);
        Set(Export, ExportCommand, Texts.Export);
        Validate.IsVisible &= IsWide;
        Export.IsVisible &= IsWide;
        More.SetText(Texts.More);
        More.IsVisible = !IsWide && (ValidateCommand ?? ExportCommand) is not null;

        Save.Command = SaveCommand;
        Save.Text = Texts.Save;
        Save.IsVisible = SaveCommand is not null;
        Save.BackgroundColor = AccentColor;
        Save.TextColor = GetLuminance(AccentColor) > 0.179 ? Colors.Black : Colors.White; // equal contrast with both at 0.179

        Bar.IsVisible = new[] { Undo, Redo, AddImage, Validate, Export, More }.Any(x => x.IsVisible);
        Grid.SetRow(Bar, IsWide ? 0 : 1);
        Grid.SetRow(Save, IsWide ? 0 : 1);
        Bar.HorizontalOptions = IsWide ? LayoutOptions.Fill : LayoutOptions.Center;
        Bar.VerticalOptions = IsWide ? LayoutOptions.Fill : LayoutOptions.End;
        Bar.Margin = IsWide ? 0 : 16;
        Bar.StrokeShape = new RoundRectangle { CornerRadius = IsWide ? 0 : 28 };
        Bar.Shadow = IsWide ? null! : CreateShadow();
        Save.VerticalOptions = IsWide ? LayoutOptions.Center : LayoutOptions.Start;
        Save.Margin = IsWide ? new Thickness(8) : 16;
        Save.Shadow = IsWide ? null! : CreateShadow();
    }

    private static void Set(IconButton button, ICommand? command, string text)
    {
        button.Button.Command = command;
        button.IsVisible = command is not null;
        button.SetText(text);
    }

    // The relative luminance of WCAG, the base of its contrast ratio.
    private static double GetLuminance(Color color)
    {
        return 0.2126 * ToLinear(color.Red) + 0.7152 * ToLinear(color.Green) + 0.0722 * ToLinear(color.Blue);

        static double ToLinear(double value)
        {
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
    }

    private static Shadow CreateShadow()
    {
        return new Shadow { Brush = Brush.Black, Opacity = 0.3f, Radius = 8, Offset = new Point(0, 2) };
    }

    private async Task ShowMenuAsync()
    {
        var entries = new List<(string Text, ICommand Command)>();
        if (ValidateCommand is { } validate && validate.CanExecute(null)) entries.Add((Texts.Validate, validate));
        if (ExportCommand is { } export && export.CanExecute(null)) entries.Add((Texts.Export, export));

        var show = MenuPresenter ?? ShowActionSheetAsync;
        var selected = await show(Texts.More, Texts.Cancel, entries.Select(x => x.Text).ToArray());
        var command = entries.FirstOrDefault(x => x.Text == selected).Command;
        if (command?.CanExecute(null) == true) command.Execute(null);
    }

    private async Task<string?> ShowActionSheetAsync(string title, string cancel, string[] entries)
    {
        Element? element = this;
        while (element is not null and not Page) element = element.Parent;
        return element is Page page ? await page.DisplayActionSheetAsync(title, cancel, null, entries) : null;
    }
}
