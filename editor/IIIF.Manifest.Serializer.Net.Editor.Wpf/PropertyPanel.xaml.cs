using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using IIIF.Manifests.Serializer.Nodes;

namespace IIIF.Manifests.Serializer.Editor.Wpf;

/// <summary>
///     Fields for what a <see cref="PropertyInspector" /> offers: labels, summary, metadata, required statement, rights, and
///     behaviors of the selected resource, and what the validator says about it. What is typed is in the document at once.
/// </summary>
public partial class PropertyPanel : UserControl
{
    /// <summary>Identifies <see cref="Inspector" />.</summary>
    public static readonly DependencyProperty InspectorProperty = DependencyProperty.Register(
        nameof(Inspector), typeof(PropertyInspector), typeof(PropertyPanel),
        new PropertyMetadata(null, (d, e) => ((PropertyPanel)d).OnInspectorChanged((PropertyInspector?)e.OldValue, (PropertyInspector?)e.NewValue)));

    /// <summary>Identifies <see cref="Texts" />.</summary>
    public static readonly DependencyProperty TextsProperty = DependencyProperty.Register(
        nameof(Texts), typeof(PropertyPanelTexts), typeof(PropertyPanel), new PropertyMetadata(new PropertyPanelTexts(), (d, _) => ((PropertyPanel)d).Update()), x => x is not null);

    /// <summary>Creates a panel without fields.</summary>
    public PropertyPanel()
    {
        InitializeComponent();
        OnInspectorChanged(null, null);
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

    /// <inheritdoc />
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        // Each field is a step of its own.
        Inspector?.EndEdit();
    }

    private void OnInspectorChanged(PropertyInspector? old, PropertyInspector? value)
    {
        if (old is not null) old.PropertyChanged -= OnPropertyChanged;
        if (value is not null) value.PropertyChanged += OnPropertyChanged;
        Fields.DataContext = value;
        Update();
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PropertyInspector.Resource) or nameof(PropertyInspector.CanEdit) or nameof(PropertyInspector.CanEditDetails) or nameof(PropertyInspector.Issues)) Update();
    }

    private void Update()
    {
        var resource = Inspector?.Resource;
        Heading.Text = resource switch
        {
            Collection => Texts.Collection,
            Manifest => Texts.Manifest,
            Nodes.Canvas => Texts.Canvas,
            Structure => Texts.Range,
            _ => Texts.NothingSelected
        };
        Heading.FontSize = resource is null ? FontSize : 16;
        Heading.FontWeight = resource is null ? FontWeights.Normal : FontWeights.Bold;
        Id.Text = resource?.Id;
        Id.Visibility = GetVisibility(resource is not null);
        Labels.Visibility = GetVisibility(Inspector?.CanEdit == true);
        Details.Visibility = GetVisibility(Inspector?.CanEditDetails == true);
        IssueItems.ItemsSource = Inspector?.Issues.Select(x => new IssueItem(x)).ToList();
    }

    private static Visibility GetVisibility(bool isVisible)
    {
        return isVisible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAddTextClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is TextList list) list.Add();
    }

    private void OnRemoveTextClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TextList list, DataContext: TextRow row }) list.Remove(row);
    }

    private void OnAddMetadataClick(object sender, RoutedEventArgs e)
    {
        Inspector?.Metadata.Add();
    }

    private void OnRemoveMetadataClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is MetadataRow row) Inspector?.Metadata.Remove(row);
    }

    private void OnMoveUpClick(object sender, RoutedEventArgs e)
    {
        Move(sender, -1);
    }

    private void OnMoveDownClick(object sender, RoutedEventArgs e)
    {
        Move(sender, 1);
    }

    private void Move(object sender, int distance)
    {
        if (Inspector?.Metadata is not { } list || ((FrameworkElement)sender).DataContext is not MetadataRow row) return;

        var index = list.Rows.IndexOf(row) + distance;
        if (index >= 0 && index < list.Rows.Count) list.Move(row, index);
    }
}
