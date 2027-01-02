using System.ComponentModel;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using IIIF.Manifests.Serializer.Extensions;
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

    /// <summary>Raised after a manifest was opened, with the page and the part of it that the link leads to, if any.</summary>
    public event Action<CanvasTarget?>? Opened;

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

    /// <summary>Address of a manifest, or a link to a part of a page.</summary>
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

    /// <summary>The viewer reads and writes this.</summary>
    public int CurrentIndex
    {
        get;
        set => Set(ref field, value);
    } = -1;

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
            if (!ContentLink.TryParse(Url, out var link))
            {
                Message = "This is neither the address of a manifest nor a link to a page.";
                return;
            }

            var document = await Connection.Authenticator!.GetDocumentAsync(link.ManifestId);
            if (document.Content is null)
            {
                Message = "This manifest is restricted.";
                return;
            }

            var manifest = IiifSerializer.DeserializeManifest(document.Content);
            Manifest = manifest;
            Title = manifest.Label.FirstOrDefault()?.Value ?? "IIIF Viewer";
            Message = string.Empty;
            Opened?.Invoke(link.FindTarget(manifest));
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
