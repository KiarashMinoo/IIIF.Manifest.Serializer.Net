using System.Collections.ObjectModel;
using System.ComponentModel;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Validation;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     The properties of the selected resource, for a panel with two-way data binding. It follows the selection and the
///     document, and makes every change through the history of the document.
/// </summary>
/// <remarks>
///     Manifests, collections, canvases, and ranges can be edited. An entry of a range stands for its canvas. Of the items
///     in a collection, only the label can be edited, since a collection doesn't store more about them.
/// </remarks>
public sealed class PropertyInspector : INotifyPropertyChanged, IDisposable
{
    private readonly EditorDocument _document;
    private readonly SelectionModel _selection;
    private readonly ObservableCollection<BehaviorOption> _behaviors = [];
    private InspectedNode? _node;
    private string _rights = "";
    private bool _isUpdating;

    /// <summary>Creates an inspector.</summary>
    /// <param name="document">The document.</param>
    /// <param name="selection">The selection, shared with the trees and the canvas. Its current item is shown.</param>
    public PropertyInspector(EditorDocument document, SelectionModel selection)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _selection = selection ?? throw new ArgumentNullException(nameof(selection));

        Label = new TextList(() => CanEdit, () => Execute(_node!.SetLabel(Label!.Values.Select(x => x.Language is null ? new Label(x.Text) : new Label(x.Text, x.Language)).ToList())));
        Summary = new TextList(() => CanEditDetails, () => Execute(_node!.SetSummary(CreateDescriptions(Summary!))));
        RequiredStatementLabel = new TextList(() => CanEditDetails, StoreRequiredStatement);
        RequiredStatementValue = new TextList(() => CanEditDetails, StoreRequiredStatement);
        Metadata = new MetadataList(() => CanEditDetails ? _node : null, Execute);
        Behaviors = new ReadOnlyObservableCollection<BehaviorOption>(_behaviors);

        _selection.Changed += OnSelectionChanged;
        _document.Changed += OnDocumentChanged;
        Update();
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The resource whose properties are shown; null if nothing is selected, or nothing with properties.</summary>
    public IBaseItem? Resource { get; private set; }

    /// <summary>Whether there is a resource, and with it a <see cref="Label" /> to edit.</summary>
    public bool CanEdit => Resource is not null;

    /// <summary>Whether all other properties can be edited too.</summary>
    public bool CanEditDetails { get; private set; }

    /// <summary>The label.</summary>
    public TextList Label { get; }

    /// <summary>The summary.</summary>
    public TextList Summary { get; }

    /// <summary>The metadata.</summary>
    public MetadataList Metadata { get; }

    /// <summary>The label of the required statement. Without any text in the label and the value, there is no statement.</summary>
    public TextList RequiredStatementLabel { get; }

    /// <summary>The text of the required statement.</summary>
    public TextList RequiredStatementValue { get; }

    /// <summary>The URI of the rights statement or license; empty if there is none.</summary>
    public string Rights
    {
        get => _rights;
        set
        {
            value ??= "";
            if (_isUpdating || !CanEditDetails || _rights == value) return;

            _rights = value;
            Notify(nameof(Rights));
            Execute(_node!.SetRights(TextList.HasText(value) ? new Rights(value) : null));
        }
    }

    /// <summary>The behaviors to choose from.</summary>
    public ReadOnlyObservableCollection<BehaviorOption> Behaviors { get; }

    /// <summary>What the validator says about the resource, in the version of the document.</summary>
    public IReadOnlyList<ValidationIssue> Issues { get; private set; } = [];

    /// <summary>Call this when a field loses the focus: what is typed afterwards is another step to undo.</summary>
    public void EndEdit()
    {
        _document.History.EndCoalescing();
    }

    /// <summary>Stops following the document and the selection.</summary>
    public void Dispose()
    {
        _selection.Changed -= OnSelectionChanged;
        _document.Changed -= OnDocumentChanged;
    }

    private static List<Description> CreateDescriptions(TextList list)
    {
        return list.Values.Select(x => x.Language is null ? new Description(x.Text) : new Description(x.Text).SetLanguage(x.Language)).ToList();
    }

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        EndEdit();
        Update();
    }

    private void OnDocumentChanged(object? sender, EventArgs e)
    {
        Update();
    }

    private void StoreRequiredStatement()
    {
        var label = RequiredStatementLabel.Values.Select(x => x.Language is null ? new Label(x.Text) : new Label(x.Text, x.Language)).ToList();
        var value = CreateDescriptions(RequiredStatementValue);
        var statement = label.Count > 0 || value.Count > 0 ? new RequiredStatement(label, value) : null;

        // The command compares statements by instance, and would remember a step without a change.
        if (HasSameTexts(statement, _node!.RequiredStatement)) return;

        Execute(_node.SetRequiredStatement(statement));
    }

    private static bool HasSameTexts(RequiredStatement? x, RequiredStatement? y)
    {
        if (x is null || y is null) return x is null && y is null;

        return x.Label.Select(l => (l.Value, l.Language)).SequenceEqual(y.Label.Select(l => (l.Value, l.Language)))
               && x.Value.Select(d => (d.Value, d.Language)).SequenceEqual(y.Value.Select(d => (d.Value, d.Language)));
    }

    private void StoreBehavior(string value, bool isSelected)
    {
        if (_isUpdating) return;

        var behavior = new Behavior(value);
        Execute(isSelected ? _node!.AddBehavior(behavior) : _node!.RemoveBehavior(behavior), false);
    }

    private void Execute(IEditCommand command)
    {
        Execute(command, true);
    }

    private void Execute(IEditCommand command, bool coalesce)
    {
        try
        {
            _document.History.Execute(command, coalesce);
        }
        catch
        {
            // Shows what the document still says.
            Reset();
            throw;
        }
    }

    private void Update()
    {
        var (resource, canEditDetails) = Resolve(_selection.Current);
        if (!ReferenceEquals(resource, Resource) || canEditDetails != CanEditDetails)
        {
            Resource = resource;
            CanEditDetails = canEditDetails;
            _node = InspectedNode.Create(resource);
            Reset();
            Notify(nameof(Resource));
            Notify(nameof(CanEdit));
            Notify(nameof(CanEditDetails));
        }
        else if (_node is not null)
        {
            Show((list, values) => list.Update(values), () => Metadata.Update(_node.Metadata));
        }

        var issues = resource is null ? [] : _document.Issues.Where(x => ReferenceEquals(x.Resource, resource)).ToList();
        if (issues.SequenceEqual(Issues)) return;

        Issues = issues.AsReadOnly();
        Notify(nameof(Issues));
    }

    private void Reset()
    {
        foreach (var option in _behaviors) option.Detach();
        _behaviors.Clear();
        if (CanEditDetails)
            foreach (var value in IiifValidator.GetValidBehaviors(Resource!))
                _behaviors.Add(new BehaviorOption(value, true, false, StoreBehavior));

        Show((list, values) => list.Reset(values), () => Metadata.Reset(CanEditDetails ? _node!.Metadata : []));
    }

    private void Show(Action<TextList, IEnumerable<(string, string?)>> show, Action showMetadata)
    {
        var details = CanEditDetails ? _node : null;
        _isUpdating = true;
        try
        {
            show(Label, _node?.Label.Select(x => (x.Value, x.Language)) ?? []);
            show(Summary, details?.Summary.Select(x => (x.Value, x.Language)) ?? []);
            show(RequiredStatementLabel, details?.RequiredStatement?.Label.Select(x => (x.Value, x.Language)) ?? []);
            show(RequiredStatementValue, details?.RequiredStatement?.Value.Select(x => (x.Value, x.Language)) ?? []);
            showMetadata();

            var rights = details?.Rights?.Value ?? "";
            if (_rights != rights && (TextList.HasText(_rights) || TextList.HasText(rights)))
            {
                _rights = rights;
                Notify(nameof(Rights));
            }

            var behaviors = details?.Behavior.Select(x => x.Value).ToHashSet() ?? [];
            foreach (var option in _behaviors) option.Update(behaviors.Contains(option.Value));
            foreach (var value in behaviors.Where(x => _behaviors.All(option => option.Value != x)))
                _behaviors.Add(new BehaviorOption(value, false, true, StoreBehavior));
        }
        finally
        {
            _isUpdating = false;
        }
    }

    private (IBaseItem? Resource, bool CanEditDetails) Resolve(IBaseItem? item)
    {
        if (ReferenceEquals(item, _document.Resource)) return (item, true);
        if (_document.Resource is not Manifest manifest)
            return item is Manifest or Collection && ((Collection)_document.Resource).Items.Any(x => ReferenceEquals(x, item)) ? (item, false) : default;

        IBaseItem? resource = item switch
        {
            Canvas or Structure => item,
            CanvasReference => new ManifestScope(manifest).FindCanvas(item.Id),
            RangeReference => new ManifestScope(manifest).FindRange(item.Id),
            _ => null
        };
        return (resource, resource is not null);
    }

    private void Notify(string property)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }
}
