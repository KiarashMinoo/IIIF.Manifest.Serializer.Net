using System.Text;
using ModelContextProtocol;

namespace IIIF.Manifests.Serializer.Mcp;

/// <summary>Loads the documents that an assistant names, within the limits of <see cref="ServerOptions" />.</summary>
internal sealed class DocumentSource : IDisposable
{
    public const int MaxBytes = 20 * 1024 * 1024;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly List<(Uri Address, string Json)> _downloads = [];
    private readonly HttpClient _http;
    private readonly ServerOptions _options;

    public DocumentSource(ServerOptions options) : this(options, CreateHandler(options))
    {
    }

    internal DocumentSource(ServerOptions options, HttpMessageHandler handler)
    {
        _options = options;
        _http = new HttpClient(handler) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("IIIF.Manifest.Serializer.Net.Mcp");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/ld+json, application/json;q=0.9, */*;q=0.1");
    }

    public void Dispose()
    {
        _http.Dispose();
    }

    /// <param name="source">An address, the JSON itself, or the name of a file in <see cref="ServerOptions.Folder" />.</param>
    /// <param name="reuse">
    ///     Don't download an address again that was loaded just before, for the next part of an answer. Otherwise the parts might not fit
    ///     together.
    /// </param>
    /// <param name="cancellationToken">Cancels loading.</param>
    /// <exception cref="McpException">The document can't be loaded. Its message is meant for the assistant.</exception>
    public async Task<string> LoadAsync(string source, bool reuse, CancellationToken cancellationToken)
    {
        source = source.Trim();
        if (source.Length == 0) throw new McpException("The source is empty.");

        if (source[0] is '{' or '[')
            return Encoding.UTF8.GetByteCount(source) <= MaxBytes ? source : throw TooLarge();

        if (source.Contains("://"))
        {
            if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new McpException("Only http and https addresses can be loaded.");

            if (reuse && FindDownload(uri) is { } known) return known;

            var json = await DownloadAsync(uri, cancellationToken);
            KeepDownload(uri, json);
            return json;
        }

        var path = Resolve(source);
        if (!File.Exists(path)) throw new McpException($"There is no file '{source}' in the shared folder.");

        try
        {
            await using var file = File.OpenRead(path);
            return await ReadAsync(file, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new McpException($"The file '{source}' can't be read.", ex);
        }
    }

    /// <summary>Creates a file in <see cref="ServerOptions.Folder" />. An existing one is never replaced.</summary>
    /// <exception cref="McpException">The file exists or can't be created. Its message is meant for the assistant.</exception>
    public async Task SaveAsync(string fileName, string json, CancellationToken cancellationToken)
    {
        var path = Resolve(fileName);
        if (Path.Exists(path)) throw new McpException($"'{fileName}' already exists and isn't replaced. Choose another name.");

        try
        {
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            await file.WriteAsync(Encoding.UTF8.GetBytes(json), cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new McpException($"'{fileName}' can't be created. Its folder has to exist.", ex);
        }
    }

    private string? FindDownload(Uri uri)
    {
        lock (_downloads) return _downloads.Find(x => x.Address == uri).Json;
    }

    // Two, because that is what a comparison needs.
    private void KeepDownload(Uri uri, string json)
    {
        lock (_downloads)
        {
            _downloads.RemoveAll(x => x.Address == uri);
            if (_downloads.Count == 2) _downloads.RemoveAt(0);
            _downloads.Add((uri, json));
        }
    }

    private static SocketsHttpHandler CreateHandler(ServerOptions options)
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.All,
            MaxAutomaticRedirections = 5,
            UseCookies = false,
            // With a proxy, only the proxy would know which address is connected to.
            UseProxy = options.AllowPrivateHosts
        };
        if (!options.AllowPrivateHosts) handler.ConnectCallback = PublicNetwork.ConnectAsync;
        return handler;
    }

    private async Task<string> DownloadAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode) throw new McpException($"The server answered with {(int)response.StatusCode} ({response.StatusCode}).");

            await using var content = await response.Content.ReadAsStreamAsync(timeout.Token);
            return await ReadAsync(content, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new McpException($"The server didn't send the document within {Timeout.TotalSeconds:0} seconds.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or PrivateAddressException)
        {
            for (var inner = ex; inner is not null; inner = inner.InnerException)
                if (inner is PrivateAddressException)
                    throw new McpException($"{inner.Message} The user can allow this by starting the server with --allow-private-hosts.", ex);

            throw new McpException($"The address can't be loaded: {ex.Message}", ex);
        }
    }

    // Counts what arrives after decompression, since a small answer can unpack to gigabytes and Content-Length can be missing or wrong.
    private static async Task<string> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var content = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (content.Length + read > MaxBytes) throw TooLarge();
            content.Write(buffer, 0, read);
        }

        content.Position = 0;
        using var reader = new StreamReader(content, Encoding.UTF8);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    private string Resolve(string fileName)
    {
        if (_options.Folder is not { } folder)
            throw new McpException("The source has to be an http(s) address or the JSON itself. The user can share a folder by starting the server with --folder.");

        var outside = new McpException("Only .json files inside the shared folder can be used.");
        if (!fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || fileName.Contains('\0')) throw outside;

        var path = Path.GetFullPath(fileName, folder);
        var relative = Path.GetRelativePath(folder, path);
        // A colon would name an alternate data stream on Windows.
        if (Path.IsPathRooted(relative) || relative.Contains(':')) throw outside;

        var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (parts[0] == "..") throw outside;

        // A link inside the folder could lead out of it.
        var current = folder;
        foreach (var part in parts)
        {
            current = Path.Combine(current, part);
            if (new FileInfo(current).LinkTarget is not null) throw outside;
        }

        return path;
    }

    private static McpException TooLarge()
    {
        return new McpException($"The document is larger than {MaxBytes / 1024 / 1024} MB.");
    }
}
