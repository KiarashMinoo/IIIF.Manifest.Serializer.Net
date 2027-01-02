using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using IIIF.Manifests.Serializer.Viewer.Wpf;
using Microsoft.Win32;

namespace IIIF.Manifests.Serializer.Editor.Wpf.Demo;

/// <summary>
///     Opens and saves manifests. Knows nothing about the controls that edit them.
/// </summary>
public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private const string Filter = "IIIF manifests|*.json|All files|*.*";

    private readonly Command _saveCommand;
    private string? _path;

    public MainViewModel()
    {
        OpenCommand = new Command(() => OpenAsync(Address));
        OpenFileCommand = new Command(OpenFileAsync);
        _saveCommand = new Command(SaveAsync, () => Document is { HasChanges: true, IsSaving: false });
        Address = Environment.GetCommandLineArgs().ElementAtOrDefault(1) ?? "https://iiif.io/api/cookbook/recipe/0024-book-4-toc/manifest.json";
        OpenCommand.Execute(null);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Supports restricted images. One connection for the whole application is enough.</summary>
    public ViewerConnection Connection { get; } = ViewerConnection.CreateWithSignIn();

    public ICommand OpenCommand { get; }

    public ICommand OpenFileCommand { get; }

    public ICommand SaveCommand => _saveCommand;

    /// <summary>The URL or path of a manifest.</summary>
    public string Address
    {
        get;
        set => Set(ref field, value);
    }

    public EditorDocument? Document
    {
        get;
        private set => Set(ref field, value);
    }

    public string Title => Document is null ? "IIIF Editor" : $"{(Document.HasChanges ? "*" : "")}{(_path is null ? "Not saved yet" : Path.GetFileName(_path))} - IIIF Editor";

    public string Message
    {
        get;
        set => Set(ref field, value);
    } = string.Empty;

    public void Dispose()
    {
        Document?.Dispose();
        Connection.Dispose();
    }

    /// <summary>Asks the user if there are changes that would be lost.</summary>
    public bool CanDiscardChanges()
    {
        return Document is not { HasChanges: true } || MessageBox.Show("Discard the changes?", "IIIF Editor", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    }

    /// <summary>Annotations can only be saved in 3.0. Asks the user before a 2.x document becomes one.</summary>
    /// <returns>Whether the document can have annotations now.</returns>
    public bool UseVersionWithAnnotations()
    {
        if (Document is not { } document) return false;
        if (document.Version == IiifPresentationVersion.V3_0) return true;
        if (MessageBox.Show("Annotations can only be saved in version 3.0. Convert this 2.x document?", "IIIF Editor", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return false;

        document.Version = IiifPresentationVersion.V3_0;
        // Not over the original.
        _path = null;
        UpdateState();
        return true;
    }

    private async Task OpenFileAsync()
    {
        var dialog = new OpenFileDialog { Filter = Filter };
        if (dialog.ShowDialog() == true) await OpenAsync(dialog.FileName);
    }

    private async Task OpenAsync(string address)
    {
        Message = "Loading…";
        try
        {
            var isFile = File.Exists(address);
            var json = isFile ? await File.ReadAllTextAsync(address) : (await Connection.Authenticator!.GetDocumentAsync(address)).Content;
            if (json is null)
            {
                Message = "This manifest is restricted.";
                return;
            }

            var manifest = IiifSerializer.DeserializeManifest(json);
            // Keeps a 2.x file in its version. Older ones are saved as 3.0, and not over the original.
            var version = IiifPresentationVersionDetector.Detect(json);
            var canKeepVersion = version is IiifPresentationVersion.V2_0 or IiifPresentationVersion.V2_1 or IiifPresentationVersion.V3_0;
            var document = new EditorDocument(manifest, canKeepVersion ? version : IiifPresentationVersion.V3_0);

            // Only now, since the user can go on editing while the next manifest is loaded.
            Message = string.Empty;
            if (!CanDiscardChanges())
            {
                document.Dispose();
                return;
            }

            Show(document, isFile && canKeepVersion ? address : null);
            Address = address;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or HttpRequestException or OperationCanceledException or InvalidOperationException or Newtonsoft.Json.JsonException or UriFormatException)
        {
            Message = exception.Message;
        }
    }

    private void Show(EditorDocument document, string? path)
    {
        var old = Document;
        _path = path;
        document.PropertyChanged += OnDocumentChanged;
        Document = document;
        UpdateState();

        // After the editor has let go of it.
        if (old is null) return;
        old.PropertyChanged -= OnDocumentChanged;
        old.Dispose();
    }

    private async Task SaveAsync()
    {
        if (Document is not { } document) return;

        // Asks before saving starts. A writer that returns without writing would mark the document as saved.
        var path = _path;
        if (path is null)
        {
            var dialog = new SaveFileDialog { Filter = Filter, FileName = "manifest.json", DefaultExt = ".json" };
            if (dialog.ShowDialog() != true) return;
            path = dialog.FileName;
        }

        document.Writer = (json, cancellationToken) => WriteAsync(path, json, cancellationToken);
        try
        {
            await document.SaveAsync();
            if (Document != document) return;

            _path = path;
            Message = $"Saved {path} as Presentation API {(document.Version == IiifPresentationVersion.V3_0 ? "3.0" : "2.x")}";
            UpdateState();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Message = exception.Message;
        }
    }

    // Keeps the old file if writing fails halfway.
    private static async Task WriteAsync(string path, string json, CancellationToken cancellationToken)
    {
        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, json, cancellationToken);
        File.Move(temporary, path, true);
    }

    private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EditorDocument.HasChanges) or nameof(EditorDocument.IsSaving)) UpdateState();
    }

    private void UpdateState()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
        _saveCommand.NotifyChanged();
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private sealed class Command(Func<Task> execute, Func<bool>? canExecute = null) : ICommand
    {
        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter)
        {
            return canExecute?.Invoke() ?? true;
        }

        public async void Execute(object? parameter)
        {
            await execute();
        }

        public void NotifyChanged()
        {
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
