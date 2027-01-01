using System.ComponentModel;
using System.Windows.Input;
using IIIF.Manifests.Serializer.ChangeTracking;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Validation;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     A manifest or collection that is being edited: its history, what the validator says about it, and saving it. Not
///     thread-safe: use it from the UI thread.
/// </summary>
public sealed class EditorDocument : INotifyPropertyChanged, IDisposable
{
    private readonly Command _saveCommand;
    private IiifPresentationVersion _version;
    private int _revision;
    private bool _isBaselineOutdated;
    private bool _isOutdated;

    /// <summary>Opens a manifest for editing.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="version">The Presentation API version to save it in.</param>
    /// <param name="history">A history that exists already; by default, a new one.</param>
    public EditorDocument(Manifest manifest, IiifPresentationVersion version = IiifPresentationVersion.V3_0, EditHistory? history = null)
        : this((IBaseItem)manifest, version, history)
    {
    }

    /// <summary>Opens a collection for editing.</summary>
    /// <param name="collection">The collection.</param>
    /// <param name="version">The Presentation API version to save it in.</param>
    /// <param name="history">A history that exists already; by default, a new one.</param>
    public EditorDocument(Collection collection, IiifPresentationVersion version = IiifPresentationVersion.V3_0, EditHistory? history = null)
        : this((IBaseItem)collection, version, history)
    {
    }

    private EditorDocument(IBaseItem resource, IiifPresentationVersion version, EditHistory? history)
    {
        Resource = resource ?? throw new ArgumentNullException(nameof(resource));
        CheckVersion(version);
        _version = version;
        History = history ?? new EditHistory();
        _saveCommand = new Command(this);
        HasChanges = Tracked.HasChanges;
        Issues = Validate();
        ((INotifyPropertyChanged)resource).PropertyChanged += OnResourceChanged;
        History.Completed += OnStepCompleted;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    ///     Raised when <see cref="SaveCommand" /> fails. Without a handler, the exception is thrown instead, and probably ends
    ///     the application.
    /// </summary>
    public event EventHandler<SaveFailedEventArgs>? SaveFailed;

    /// <summary>Raised after every step or other change, when <see cref="Issues" /> is up to date.</summary>
    internal event EventHandler? Changed;

    /// <summary>The <see cref="Manifest" /> or <see cref="Collection" />.</summary>
    public IBaseItem Resource { get; }

    /// <summary>The history through which all changes have to be made.</summary>
    public EditHistory History { get; }

    /// <summary>
    ///     The Presentation API version to save in. <see cref="Issues" /> is about this version, including what it can't
    ///     express.
    /// </summary>
    public IiifPresentationVersion Version
    {
        get => _version;
        set
        {
            if (_version == value) return;

            CheckVersion(value);
            _version = value;
            Notify(nameof(Version));
            UpdateIssues();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>What the validator finds in the document as it is now. Errors don't prevent saving.</summary>
    public IReadOnlyList<ValidationIssue> Issues { get; private set; }

    /// <summary>Whether there are no errors. There may be warnings.</summary>
    public bool IsValid => Issues.All(x => x.Severity != IiifValidationSeverity.Error);

    /// <summary>Whether the document differs from what was saved last, or else from what was opened.</summary>
    public bool HasChanges { get; private set; }

    /// <summary>Whether the document is being written.</summary>
    public bool IsSaving { get; private set; }

    /// <summary>
    ///     Stores the JSON, e.g. in a file or on a server. To keep the old content if that fails halfway, write to a new file
    ///     and then replace the old one.
    /// </summary>
    public Func<string, CancellationToken, Task>? Writer
    {
        get;
        set
        {
            if (field == value) return;

            field = value;
            Notify(nameof(Writer));
            _saveCommand.NotifyChanged();
        }
    }

    /// <summary>
    ///     <see cref="SaveAsync" /> for a button or a keyboard shortcut. Enabled while there are changes and a
    ///     <see cref="Writer" />. Failures are reported by <see cref="SaveFailed" />.
    /// </summary>
    public ICommand SaveCommand => _saveCommand;

    private IIiifChangeTrackable Tracked => (IIiifChangeTrackable)Resource;

    /// <summary>
    ///     Writes the document with the <see cref="Writer" />. Once that has succeeded, the document has no changes anymore,
    ///     unless it was edited in the meantime.
    /// </summary>
    /// <exception cref="InvalidOperationException">There is no <see cref="Writer" />, or the document is already being saved.</exception>
    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        if (IsSaving) throw new InvalidOperationException("The document is already being saved.");
        var writer = Writer ?? throw new InvalidOperationException($"Set {nameof(Writer)} first.");

        // What is typed from now on is a step of its own. Otherwise undoing couldn't return to what was saved.
        History.EndCoalescing();
        var json = Serialize();
        var revision = _revision;
        SetIsSaving(true);
        try
        {
            // Returns to the calling thread, since the document belongs to it.
            await writer(json, cancellationToken);

            // After an edit, the model can't be told anymore what was saved. It still compares with the state before then.
            _isBaselineOutdated = _revision != revision;
            if (!_isBaselineOutdated) Tracked.AcceptChanges();
            UpdateHasChanges();
        }
        finally
        {
            SetIsSaving(false);
        }
    }

    /// <summary>Returns the document as JSON, e.g. to export it. It doesn't count as saved.</summary>
    /// <param name="version">The Presentation API version; by default, <see cref="Version" />.</param>
    public string Serialize(IiifPresentationVersion? version = null)
    {
        var options = new IiifSerializerOptions(version ?? Version);
        return Resource is Manifest manifest ? IiifSerializer.Serialize(manifest, options) : IiifSerializer.Serialize((Collection)Resource, options);
    }

    /// <summary>
    ///     Returns a manifest with only what was changed since it was last saved, as JSON. It can't express everything, such as
    ///     removed or reordered canvases: see <see cref="GetChangeSet" />. The changes don't count as saved.
    /// </summary>
    /// <param name="version">The Presentation API version; by default, <see cref="Version" />.</param>
    /// <exception cref="NotSupportedException">The document is a collection.</exception>
    public string SerializeChanges(IiifPresentationVersion? version = null)
    {
        return IiifSerializer.SerializeChangedOnly(GetManifest(), new IiifSerializerOptions(version ?? Version));
    }

    /// <summary>Returns all changes of the manifest since it was last saved, including removals.</summary>
    /// <exception cref="NotSupportedException">The document is a collection.</exception>
    public IiifChangeSet GetChangeSet()
    {
        return GetManifest().GetChangeSet();
    }

    /// <summary>Stops following the document.</summary>
    public void Dispose()
    {
        ((INotifyPropertyChanged)Resource).PropertyChanged -= OnResourceChanged;
        History.Completed -= OnStepCompleted;
    }

    private static void CheckVersion(IiifPresentationVersion version)
    {
        if (version is not (IiifPresentationVersion.V2_0 or IiifPresentationVersion.V2_1 or IiifPresentationVersion.V3_0))
            throw new ArgumentOutOfRangeException(nameof(version), version, "Documents can be saved as 2.0, 2.1, and 3.0.");
    }

    private Manifest GetManifest()
    {
        return Resource as Manifest ?? throw new NotSupportedException("Only the changes of a manifest can be exported.");
    }

    private void OnResourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        _revision++;
        _isOutdated = true;
        // E.g. replacing an entry removes it first. Nobody needs to see that.
        if (!History.IsRunning) Update();
    }

    private void OnStepCompleted(object? sender, EventArgs e)
    {
        if (_isOutdated) Update();
    }

    private void Update()
    {
        _isOutdated = false;
        UpdateHasChanges();
        UpdateIssues();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateHasChanges()
    {
        var hasChanges = _isBaselineOutdated || Tracked.HasChanges;
        if (HasChanges == hasChanges) return;

        HasChanges = hasChanges;
        Notify(nameof(HasChanges));
        _saveCommand.NotifyChanged();
    }

    private void SetIsSaving(bool value)
    {
        IsSaving = value;
        Notify(nameof(IsSaving));
        _saveCommand.NotifyChanged();
    }

    private void UpdateIssues()
    {
        var wasValid = IsValid;
        var issues = Validate();
        if (issues.SequenceEqual(Issues)) return;

        Issues = issues;
        Notify(nameof(Issues));
        if (IsValid != wasValid) Notify(nameof(IsValid));
    }

    private IReadOnlyList<ValidationIssue> Validate()
    {
        var options = new IiifValidationOptions(Version);
        var result = Resource is Manifest manifest ? IiifValidator.ValidateManifest(manifest, options) : IiifValidator.ValidateCollection((Collection)Resource, options);

        // Positions in the paths are only right until the next change.
        var canvases = new Lazy<List<Canvas>>(() => ((Manifest)Resource).Items.OfType<Canvas>().ToList());
        return result.Errors.Select(x => CreateIssue(x, canvases)).ToList().AsReadOnly();
    }

    private ValidationIssue CreateIssue(IiifValidationError error, Lazy<List<Canvas>> canvases)
    {
        const string items = ".items[";
        const string structures = ".structures[";

        var resource = Resource;
        var path = error.Path.TrimStart('$');
        while (path.StartsWith(items, StringComparison.Ordinal) || path.StartsWith(structures, StringComparison.Ordinal))
        {
            var start = path.IndexOf('[') + 1;
            var end = path.IndexOf(']');
            if (!int.TryParse(path[start..end], out var index)) break;

            resource = resource switch
            {
                Manifest manifest when path.StartsWith(structures, StringComparison.Ordinal) => manifest.Structures.ElementAt(index),
                Manifest => canvases.Value[index],
                Structure range => range.Items.ElementAt(index),
                _ => resource
            };
            path = path[(end + 1)..];
        }

        return new ValidationIssue(resource, path.Length > 1 ? path[1..] : null, error);
    }

    private void Notify(string property)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }

    private sealed class Command(EditorDocument document) : ICommand
    {
        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter)
        {
            return document is { HasChanges: true, IsSaving: false, Writer: not null };
        }

        public async void Execute(object? parameter)
        {
            // Keyboard shortcuts may not ask first.
            if (!CanExecute(parameter)) return;

            try
            {
                await document.SaveAsync();
            }
            catch (Exception exception) when (document.SaveFailed is not null)
            {
                document.SaveFailed?.Invoke(document, new SaveFailedEventArgs(exception));
            }
        }

        public void NotifyChanged()
        {
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
