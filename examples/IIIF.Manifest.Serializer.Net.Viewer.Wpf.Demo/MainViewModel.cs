using System.ComponentModel;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using IIIF.Manifests.Serializer.Nodes;

namespace IIIF.Manifests.Serializer.Viewer.Wpf.Demo;

/// <summary>
///     Loads a manifest and keeps track of the page. Knows nothing about the control.
/// </summary>
public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    public MainViewModel()
    {
        OpenCommand = new Command(OpenAsync);
        Url = Environment.GetCommandLineArgs().ElementAtOrDefault(1) ?? Examples[0];
        OpenCommand.Execute(null);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string[] Examples { get; } =
    [
        "https://iiif.io/api/cookbook/recipe/0009-book-1/manifest.json",
        "https://iiif.io/api/cookbook/recipe/0024-book-4-toc/manifest.json",
        "https://iiif.io/api/cookbook/recipe/0011-book-3-behavior/manifest-continuous.json",
        "https://iiif.io/api/cookbook/recipe/0010-book-2-viewing-direction/manifest-rtl.json"
    ];

    /// <summary>Supports restricted images. One connection for the whole application is enough.</summary>
    public ViewerConnection Connection { get; } = ViewerConnection.CreateWithSignIn();

    public ICommand OpenCommand { get; }

    public string Url
    {
        get;
        set => Set(ref field, value);
    }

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

    public void Dispose()
    {
        Connection.Dispose();
    }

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

    private sealed class Command(Func<Task> execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter)
        {
            return true;
        }

        public async void Execute(object? parameter)
        {
            await execute();
        }
    }
}
