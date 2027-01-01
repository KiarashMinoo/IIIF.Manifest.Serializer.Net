using System.Windows;
using System.Windows.Controls;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Validation;

namespace IIIF.Manifests.Serializer.Editor.Wpf;

/// <summary>Shows what the validator says about the whole document.</summary>
internal partial class IssueList : UserControl
{
    public IssueList()
    {
        InitializeComponent();
    }

    /// <summary>Raised when the user clicks an issue.</summary>
    public event EventHandler<ValidationIssue>? IssueSelected;

    public event EventHandler? Closed;

    public IReadOnlyList<ValidationIssue> Issues { get; private set; } = [];

    /// <summary>Returns what to call a resource.</summary>
    public Func<IBaseItem, string> GetName { get; init; } = x => x.Id;

    public void Update(IReadOnlyList<ValidationIssue> issues, ManifestEditorTexts texts)
    {
        CloseButton.ToolTip = texts.Close;
        Heading.Text = issues.Count == 0 ? texts.NoIssues : $"{texts.Issues}: {issues.Count}";
        if (ReferenceEquals(Issues, issues)) return;

        Issues = issues;
        // Errors first; the order is otherwise that of the document.
        List.ItemsSource = issues.OrderByDescending(x => x.Severity).Select(x => new IssueItem(x, GetName(x.Resource))).ToList();
    }

    private void OnIssueClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is IssueItem item) IssueSelected?.Invoke(this, item.Issue);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Closed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>An issue as it is shown. Its severity doesn't depend on a color.</summary>
internal sealed record IssueItem(ValidationIssue Issue, string Resource = "")
{
    public string Text => $"{(Issue.Severity == IiifValidationSeverity.Error ? "✕" : "⚠")} {Issue.Message}";

    public FontWeight Weight => Issue.Severity == IiifValidationSeverity.Error ? FontWeights.SemiBold : FontWeights.Normal;
}
