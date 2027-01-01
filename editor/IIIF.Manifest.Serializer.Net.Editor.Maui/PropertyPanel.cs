using System.Collections.ObjectModel;
using System.ComponentModel;
using IIIF.Manifests.Serializer.Nodes;
using Manifest = IIIF.Manifests.Serializer.Nodes.Manifest;

namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>
///     Fields for what a <see cref="PropertyInspector" /> offers: labels, summary, metadata, required statement, rights, and
///     behaviors of the selected resource, and what the validator says about it. What is typed is in the document at once.
/// </summary>
public sealed class PropertyPanel : ContentView
{
    private const string AddIcon = "M12,5 V19 M5,12 H19";
    private const string RemoveIcon = "M6,6 L18,18 M18,6 L6,18";
    private const string UpIcon = "M12,19 V5 M6,11 L12,5 L18,11";
    private const string DownIcon = "M12,5 V19 M6,13 L12,19 L18,13";

    /// <summary>Identifies <see cref="Inspector" />.</summary>
    public static readonly BindableProperty InspectorProperty = BindableProperty.Create(
        nameof(Inspector), typeof(PropertyInspector), typeof(PropertyPanel),
        propertyChanged: (b, old, value) => ((PropertyPanel)b).OnInspectorChanged((PropertyInspector?)old, (PropertyInspector?)value));

    /// <summary>Identifies <see cref="Texts" />.</summary>
    public static readonly BindableProperty TextsProperty = BindableProperty.Create(
        nameof(Texts), typeof(PropertyPanelTexts), typeof(PropertyPanel), new PropertyPanelTexts(), validateValue: (_, value) => value is not null,
        propertyChanged: (b, _, _) => ((PropertyPanel)b).Build());

    private readonly VerticalStackLayout _fields = new() { Padding = 16, Spacing = 8 };
    private Label _heading = new();
    private Label _id = new();
    private VerticalStackLayout _issues = [];
    private VerticalStackLayout _labels = [];
    private VerticalStackLayout _details = [];

    /// <summary>Creates a panel without fields.</summary>
    public PropertyPanel()
    {
        Content = new ScrollView { Content = _fields };
        Build();
    }

    /// <summary>The properties to show.</summary>
    public PropertyInspector? Inspector
    {
        get => (PropertyInspector?)GetValue(InspectorProperty);
        set => SetValue(InspectorProperty, value);
    }

    /// <summary>The texts, for translating them.</summary>
    public PropertyPanelTexts Texts
    {
        get => (PropertyPanelTexts)GetValue(TextsProperty);
        set => SetValue(TextsProperty, value);
    }

    internal Label Heading => _heading;

    internal VerticalStackLayout Issues => _issues;

    internal VerticalStackLayout Labels => _labels;

    internal VerticalStackLayout Details => _details;

    private void OnInspectorChanged(PropertyInspector? old, PropertyInspector? value)
    {
        if (old is not null) old.PropertyChanged -= OnPropertyChanged;
        if (value is not null) value.PropertyChanged += OnPropertyChanged;
        Build();
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PropertyInspector.Resource) or nameof(PropertyInspector.CanEdit) or nameof(PropertyInspector.CanEditDetails) or nameof(PropertyInspector.Issues)) Update();
    }

    // The lists of an inspector stay the same for all resources, so the fields are only built once.
    private void Build()
    {
        // The initial values of the properties are set before the constructor runs.
        if (_fields is null) return;

        _fields.Clear();
        _heading = new Label { FontSize = 18, FontAttributes = FontAttributes.Bold };
        _id = new Label { FontSize = 12, LineBreakMode = LineBreakMode.CharacterWrap };
        _issues = new VerticalStackLayout { Spacing = 4 };
        _labels = new VerticalStackLayout { Spacing = 8 };
        _details = new VerticalStackLayout { Spacing = 8 };
        foreach (var view in new View[] { _heading, _id, _issues, _labels, _details }) _fields.Add(view);
        Theme.SetText(_heading);
        Theme.SetText(_id);

        if (Inspector is { } inspector)
        {
            AddTexts(_labels, Texts.Label, inspector.Label, false);
            AddTexts(_details, Texts.Summary, inspector.Summary, true);
            AddMetadata(inspector.Metadata);
            AddTexts(_details, Texts.RequiredStatementLabel, inspector.RequiredStatementLabel, false);
            AddTexts(_details, Texts.RequiredStatementValue, inspector.RequiredStatementValue, true);

            _details.Add(CreateHeader(Texts.Rights, null));
            var rights = CreateEntry("https://", Texts.Rights, Keyboard.Url);
            rights.BindingContext = inspector;
            rights.SetBinding(Entry.TextProperty, static (PropertyInspector x) => x.Rights, BindingMode.TwoWay);
            _details.Add(rights);

            _details.Add(CreateHeader(Texts.Behaviors, null));
            _details.Add(CreateList(inspector.Behaviors, 0, CreateBehavior));
        }

        Update();
    }

    private void Update()
    {
        var resource = Inspector?.Resource;
        _heading.Text = resource switch
        {
            Collection => Texts.Collection,
            Manifest => Texts.Manifest,
            Nodes.Canvas => Texts.Canvas,
            Structure => Texts.Range,
            _ => Texts.NothingSelected
        };
        _heading.FontSize = resource is null ? 14 : 18;
        _heading.FontAttributes = resource is null ? FontAttributes.None : FontAttributes.Bold;
        _id.Text = resource?.Id;
        _id.IsVisible = resource is not null;
        _labels.IsVisible = Inspector?.CanEdit == true;
        _details.IsVisible = Inspector?.CanEditDetails == true;

        _issues.Clear();
        foreach (var issue in Inspector?.Issues ?? []) _issues.Add(IssueList.CreateText(issue));
        _issues.IsVisible = _issues.Count > 0;
    }

    // ---- Texts in several languages

    private void AddTexts(VerticalStackLayout target, string heading, TextList list, bool isMultiline)
    {
        target.Add(CreateHeader(heading, () => list.Add()));
        target.Add(CreateTexts(list, heading, heading, isMultiline));
    }

    private VerticalStackLayout CreateTexts(TextList? list, string placeholder, string description, bool isMultiline)
    {
        return CreateList(list?.Rows, 4, () => CreateText(list, placeholder, description, isMultiline));
    }

    private Grid CreateText(TextList? list, string placeholder, string description, bool isMultiline)
    {
        var text = CreateEditor(placeholder, description);
        if (isMultiline) text.MinimumHeightRequest = 72;
        text.SetBinding(Microsoft.Maui.Controls.Editor.TextProperty, static (TextRow x) => x.Text, BindingMode.TwoWay);

        var language = CreateEntry(Texts.Language, Texts.Language, Keyboard.Plain);
        language.VerticalOptions = LayoutOptions.Start;
        language.SetBinding(Entry.TextProperty, static (TextRow x) => x.Language, BindingMode.TwoWay);

        var row = new Grid { ColumnSpacing = 4, ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(64), new ColumnDefinition(GridLength.Auto)] };
        row.Add(text);
        row.Add(language, 1);
        row.Add(CreateButton(RemoveIcon, Texts.Remove, () =>
        {
            // The values of a metadata entry are in a list of their own.
            var owner = list ?? (row.Parent?.BindingContext as MetadataRow)?.Values;
            if (row.BindingContext is TextRow item) owner?.Remove(item);
        }), 2);
        return row;
    }

    // ---- Metadata

    private void AddMetadata(MetadataList list)
    {
        _details.Add(CreateHeader(Texts.Metadata, () => list.Add()));
        _details.Add(CreateList(list.Rows, 12, () => CreateMetadata(list)));
    }

    private Border CreateMetadata(MetadataList list)
    {
        var label = CreateEditor(Texts.MetadataLabel, Texts.MetadataLabel);
        label.FontAttributes = FontAttributes.Bold;
        label.SetBinding(Microsoft.Maui.Controls.Editor.TextProperty, static (MetadataRow x) => x.Label, BindingMode.TwoWay);

        var values = CreateTexts(null, Texts.MetadataValue, Texts.MetadataValue, false);
        values.SetBinding(BindableLayout.ItemsSourceProperty, static (MetadataRow x) => x.Values.Rows);

        var border = new Border { Padding = 8, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 8 } };
        border.SetAppThemeColor(Border.StrokeProperty, Color.FromArgb("#C4C7C5"), Color.FromArgb("#444746"));
        var buttons = new HorizontalStackLayout
        {
            HorizontalOptions = LayoutOptions.End,
            Children =
            {
                CreateButton(AddIcon, $"{Texts.Add}: {Texts.MetadataValue}", () => GetRow()?.Values.Add()),
                CreateButton(UpIcon, Texts.MoveUp, () => Move(-1)),
                CreateButton(DownIcon, Texts.MoveDown, () => Move(1)),
                CreateButton(RemoveIcon, Texts.Remove, () =>
                {
                    if (GetRow() is { } row) list.Remove(row);
                })
            }
        };
        border.Content = new VerticalStackLayout { Spacing = 4, Children = { label, values, buttons } };
        return border;

        MetadataRow? GetRow()
        {
            return border.BindingContext as MetadataRow;
        }

        void Move(int distance)
        {
            if (GetRow() is not { } row) return;

            var index = list.Rows.IndexOf(row) + distance;
            if (index >= 0 && index < list.Rows.Count) list.Move(row, index);
        }
    }

    // ---- Behaviors

    private static HorizontalStackLayout CreateBehavior()
    {
        // On Windows, it is 120 wide otherwise.
        var box = new CheckBox { MinimumWidthRequest = 44, WidthRequest = 44 };
        box.SetBinding(CheckBox.IsCheckedProperty, static (BehaviorOption x) => x.IsSelected, BindingMode.TwoWay);
        box.SetBinding(SemanticProperties.DescriptionProperty, static (BehaviorOption x) => x.Value);
        var text = new Label { VerticalOptions = LayoutOptions.Center };
        text.SetBinding(Label.TextProperty, static (BehaviorOption x) => x.Value);
        // Values that don't belong to this type of resource, but are in the document.
        text.SetBinding(OpacityProperty, static (BehaviorOption x) => x.IsValid, converter: new ValidityConverter());
        Theme.SetText(text);
        text.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => box.IsChecked = !box.IsChecked) });
        return new HorizontalStackLayout { Children = { box, text } };
    }

    private sealed class ValidityConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
        {
            return value is false ? 0.6 : 1.0;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    // ---- Parts

    private static VerticalStackLayout CreateList<T>(ReadOnlyObservableCollection<T>? items, double spacing, Func<View> createRow)
    {
        var list = new VerticalStackLayout { Spacing = spacing };
        BindableLayout.SetItemTemplate(list, new DataTemplate(createRow));
        if (items is not null) BindableLayout.SetItemsSource(list, items);
        return list;
    }

    private Grid CreateHeader(string text, Action? add)
    {
        var label = new Label { Text = text, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
        SemanticProperties.SetHeadingLevel(label, SemanticHeadingLevel.Level2);
        Theme.SetText(label);
        var header = new Grid { Margin = new Thickness(0, 8, 0, 0), ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)] };
        header.Add(label);
        if (add is not null) header.Add(CreateButton(AddIcon, $"{Texts.Add}: {text}", add), 1);
        return header;
    }

    private static IconButton CreateButton(string icon, string text, Action action)
    {
        var button = new IconButton(icon) { WidthRequest = 44, HeightRequest = 44, VerticalOptions = LayoutOptions.Start };
        button.SetText(text);
        button.Button.Clicked += (_, _) => action();
        return button;
    }

    // A field for one line would cut off the other ones of texts that have several, and change the document that way.
    private Microsoft.Maui.Controls.Editor CreateEditor(string placeholder, string description)
    {
        var editor = new Microsoft.Maui.Controls.Editor { AutoSize = EditorAutoSizeOption.TextChanges, MaximumHeightRequest = 240, Placeholder = placeholder };
        Theme.SetText(editor);
        return Prepare(editor, description);
    }

    private Entry CreateEntry(string placeholder, string description, Keyboard? keyboard = null)
    {
        var entry = new Entry { Placeholder = placeholder, Keyboard = keyboard ?? Keyboard.Default };
        Theme.SetText(entry);
        return Prepare(entry, description);
    }

    private T Prepare<T>(T field, string description) where T : InputView
    {
        SemanticProperties.SetDescription(field, description);
        field.Unfocused += (_, _) => Inspector?.EndEdit();
        return field;
    }
}
