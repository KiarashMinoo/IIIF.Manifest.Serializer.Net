using System.ComponentModel;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using IIIF.Manifests.Serializer.Viewer.Maui;
using Path = System.IO.Path;

namespace IIIF.Manifests.Serializer.Editor.Maui.Demo;

/// <summary>
///     Opens manifests, and saves them in the folder of the application. Knows nothing about the controls that edit them.
/// </summary>
/// <remarks>
///     A picked file is often only a copy, so that saving to its path wouldn't change the original. The export button of the
///     editor is the way out of the application.
/// </remarks>
public sealed class MainViewModel : INotifyPropertyChanged
{
    private static readonly string Folder = Path.Combine(FileSystem.AppDataDirectory, "manifests");

    private static readonly PickOptions JsonFiles = new()
    {
        FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
        {
            [DevicePlatform.Android] = ["application/json"],
            [DevicePlatform.iOS] = ["public.json"],
            [DevicePlatform.MacCatalyst] = ["public.json"],
            [DevicePlatform.WinUI] = [".json"]
        })
    };

    private readonly Command _saveCommand;
    private string _address = "https://iiif.io/api/cookbook/recipe/0024-book-4-toc/manifest.json";
    private EditorDocument? _document;
    private string? _path;

    public MainViewModel()
    {
        OpenAddressCommand = new Command(async () => await OpenAddressAsync());
        OpenFileCommand = new Command(async () => await OpenFileAsync());
        OpenSavedCommand = new Command(async () => await OpenSavedAsync());
        _saveCommand = new Command(async () => await SaveAsync(), () => Document is { HasChanges: true, IsSaving: false });
        _ = OpenAsync(() => DownloadAsync(_address), null);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Asks for a text, with a suggestion. Returns null if the user cancels.</summary>
    public required Func<string, string, Task<string?>> AskAsync { get; init; }

    public required Func<string, Task<bool>> ConfirmAsync { get; init; }

    /// <summary>Lets the user choose an entry. Returns null if the user cancels.</summary>
    public required Func<string, string[], Task<string?>> ChooseAsync { get; init; }

    /// <summary>Supports restricted images. One connection for the whole application is enough.</summary>
    public ViewerConnection Connection { get; } = ViewerConnection.CreateWithSignIn();

    public ICommand OpenAddressCommand { get; }

    public ICommand OpenFileCommand { get; }

    public ICommand OpenSavedCommand { get; }

    public ICommand SaveCommand => _saveCommand;

    public EditorDocument? Document => _document;

    public string Title => Document is null ? "IIIF Editor" : $"{(Document.HasChanges ? "*" : "")}{(_path is null ? "Not saved yet" : Path.GetFileName(_path))}";

    public string Message
    {
        get;
        set => Set(ref field, value);
    } = string.Empty;

    /// <summary>Annotations can only be saved in 3.0. Asks the user before a 2.x document becomes one.</summary>
    /// <returns>Whether the document can have annotations now.</returns>
    public async Task<bool> UseVersionWithAnnotationsAsync()
    {
        if (Document is not { } document) return false;
        if (document.Version == IiifPresentationVersion.V3_0) return true;
        if (!await ConfirmAsync("Annotations can only be saved in version 3.0. Convert this 2.x document?") || Document != document) return false;

        document.Version = IiifPresentationVersion.V3_0;
        // Not over the original.
        _path = null;
        UpdateState();
        return true;
    }

    private async Task OpenAddressAsync()
    {
        if (await AskAsync("Address of the manifest", _address) is not { } address) return;

        _address = address;
        await OpenAsync(() => DownloadAsync(address), null);
    }

    private async Task OpenFileAsync()
    {
        if (await FilePicker.Default.PickAsync(JsonFiles) is not { } file) return;

        await OpenAsync(async () =>
        {
            using var reader = new StreamReader(await file.OpenReadAsync());
            return await reader.ReadToEndAsync();
        }, null);
    }

    private async Task OpenSavedAsync()
    {
        var names = Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.json").Select(x => Path.GetFileName(x)).ToArray() : [];
        if (names.Length == 0)
        {
            Message = "Nothing was saved yet.";
            return;
        }

        if (await ChooseAsync("Saved manifests", names) is not { } name) return;

        var path = Path.Combine(Folder, name);
        await OpenAsync(async () => await File.ReadAllTextAsync(path), path);
    }

    private async Task<string?> DownloadAsync(string address)
    {
        return (await Connection.Authenticator!.GetDocumentAsync(address)).Content;
    }

    private async Task OpenAsync(Func<Task<string?>> load, string? path)
    {
        Message = "Loading…";
        try
        {
            if (await load() is not { } json)
            {
                Message = "This manifest is restricted.";
                return;
            }

            var manifest = IiifSerializer.DeserializeManifest(json);
            // Keeps a 2.x document in its version.
            var version = IiifPresentationVersionDetector.Detect(json);
            var document = new EditorDocument(manifest, version is IiifPresentationVersion.V2_0 or IiifPresentationVersion.V2_1 ? version : IiifPresentationVersion.V3_0);

            // Only now, since the user can go on editing while the next manifest is loaded.
            Message = string.Empty;
            if (Document is { HasChanges: true } && !await ConfirmAsync("Discard the changes?"))
            {
                document.Dispose();
                return;
            }

            Show(document, path);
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
        Set(ref _document, document, nameof(Document));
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
        var path = _path ?? await AskForPathAsync();
        if (path is null || Document != document) return;

        document.Writer = (json, cancellationToken) => WriteAsync(path, json, cancellationToken);
        try
        {
            await document.SaveAsync();
            if (Document != document) return;

            _path = path;
            Message = "Saved. Use Export to send the file to another application.";
            UpdateState();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Message = exception.Message;
        }
    }

    private async Task<string?> AskForPathAsync()
    {
        if (await AskAsync("File name", "manifest") is not { } name) return null;

        name = string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim();
        if (name.Length == 0) return null;

        var path = Path.Combine(Folder, name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? name : name + ".json");
        return !File.Exists(path) || await ConfirmAsync($"Replace {Path.GetFileName(path)}?") ? path : null;
    }

    // Keeps the old file if writing fails halfway.
    private static async Task WriteAsync(string path, string json, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Folder);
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
        _saveCommand.ChangeCanExecute();
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
