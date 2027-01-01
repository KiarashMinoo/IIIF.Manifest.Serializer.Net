using IIIF.Manifests.Serializer.Validation;
using IIIF.Manifests.Serializer.Shared;

namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>Shows what the validator says about the whole document.</summary>
internal sealed class IssueList : ContentView
{
    private readonly Label _title = new() { FontSize = 18, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
    private readonly IconButton _close = new("M6,6 L18,18 M18,6 L6,18");
    private readonly CollectionView _list;

    public IssueList()
    {
        Theme.SetText(_title);
        _close.Button.Clicked += (_, _) => Closed?.Invoke(this, EventArgs.Empty);
        _list = new CollectionView { SelectionMode = SelectionMode.None, ItemTemplate = new DataTemplate(CreateCell) };

        var header = new Grid { Padding = new Thickness(16, 8, 8, 8), ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)] };
        header.Add(_title);
        header.Add(_close, 1);
        var layout = new Grid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)] };
        layout.Add(header);
        layout.Add(_list, 0, 1);
        Content = layout;
    }

    /// <summary>Raised when the user taps an issue.</summary>
    public event EventHandler<ValidationIssue>? IssueSelected;

    public event EventHandler? Closed;

    public string Title => _title.Text;

    public IReadOnlyList<ValidationIssue> Issues { get; private set; } = [];

    public IconButton Close => _close;

    /// <summary>Returns what to call a resource.</summary>
    public Func<IBaseItem, string> GetName { get; init; } = x => x.Id;

    public void Update(IReadOnlyList<ValidationIssue> issues, ManifestEditorTexts texts)
    {
        _close.SetText(texts.Close);
        _title.Text = issues.Count == 0 ? texts.NoIssues : $"{texts.Issues}: {issues.Count}";
        if (ReferenceEquals(Issues, issues)) return;

        Issues = issues;
        // Errors first; the order is otherwise that of the document.
        _list.ItemsSource = issues.OrderByDescending(x => x.Severity).ToList();
    }

    /// <summary>Creates the text of an issue. Its severity is also recognizable without the color.</summary>
    public static Label CreateText(ValidationIssue issue)
    {
        var label = new Label { Text = GetText(issue) };
        SetColor(label, issue);
        return label;
    }

    internal void OnTapped(ValidationIssue issue)
    {
        IssueSelected?.Invoke(this, issue);
    }

    private static string GetText(ValidationIssue issue)
    {
        return $"{(issue.Severity == IiifValidationSeverity.Error ? "✕" : "⚠")} {issue.Message}";
    }

    private static void SetColor(Label label, ValidationIssue issue)
    {
        if (issue.Severity == IiifValidationSeverity.Error) label.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb("#B3261E"), Color.FromArgb("#F2B8B5"));
        else Theme.SetText(label);
    }

    private VerticalStackLayout CreateCell()
    {
        var text = new Label();
        var resource = new Label { FontSize = 12, Opacity = 0.8 };
        Theme.SetText(resource);
        var cell = new VerticalStackLayout { Padding = new Thickness(16, 8), MinimumHeightRequest = 44, Children = { text, resource } };
        cell.BindingContextChanged += (_, _) =>
        {
            if (cell.BindingContext is not ValidationIssue issue) return;

            text.Text = GetText(issue);
            SetColor(text, issue);
            resource.Text = GetName(issue.Resource);
        };
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) =>
        {
            if (cell.BindingContext is ValidationIssue issue) OnTapped(issue);
        };
        cell.GestureRecognizers.Add(tap);
        return cell;
    }
}
