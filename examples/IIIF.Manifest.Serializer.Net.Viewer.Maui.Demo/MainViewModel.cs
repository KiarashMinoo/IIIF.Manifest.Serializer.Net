using System.ComponentModel;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Manifest = IIIF.Manifests.Serializer.Nodes.Manifest;

namespace IIIF.Manifests.Serializer.Viewer.Maui.Demo;

/// <summary>
///     Loads a manifest and keeps track of the page. Knows nothing about the control.
/// </summary>
public sealed class MainViewModel : INotifyPropertyChanged
{
    public MainViewModel()
    {
        OpenCommand = new Command(async () => await OpenAsync());
        OpenCommand.Execute(null);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Supports restricted images. One connection for the whole application is enough.</summary>
    public ViewerConnection Connection { get; } = ViewerConnection.CreateWithSignIn();

    public ICommand OpenCommand { get; }

    public string Url
    {
        get;
        set => Set(ref field, value);
    } = "https://iiif.io/api/cookbook/recipe/0024-book-4-toc/manifest.json";

    public Manifest? Manifest
    {
        get;
        private set => Set(ref field, value);
    }

    public IReadOnlyList<TableOfContentsEntry> Contents
    {
        get;
        private set => Set(ref field, value);
    } = [];

    /// <summary>The viewer reads and writes this.</summary>
    public int CurrentIndex
    {
        get;
        set
        {
            Set(ref field, value);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PageNumber)));
        }
    } = -1;

    public int PageNumber => CurrentIndex + 1;

    public string Title
    {
        get;
        private set => Set(ref field, value);
    } = "IIIF Viewer";

    public string Message
    {
        get;
        private set => Set(ref field, value);
    } = string.Empty;

    private async Task OpenAsync()
    {
        Message = "Loading…";
        try
        {
            var document = await Connection.Authenticator!.GetDocumentAsync(Url);
            if (document.Content is null)
            {
                Message = "This manifest is restricted.";
                return;
            }

            var manifest = IiifSerializer.DeserializeManifest(document.Content);
            Manifest = manifest;
            Contents = manifest.GetTableOfContents();
            Title = manifest.Label.FirstOrDefault()?.Value ?? "IIIF Viewer";
            Message = string.Empty;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or InvalidOperationException or Newtonsoft.Json.JsonException or UriFormatException)
        {
            Message = exception.Message;
        }
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
