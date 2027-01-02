using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.ImageServer;

/// <summary>
///     Finds the images and produces the requested parts of them. Applications need it only to ask for the size of an image, for
///     example when they write a manifest.
/// </summary>
public sealed class IiifImageServer : IDisposable
{
    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".webp"];

    private readonly IFileProvider _files;
    private readonly PhysicalFileProvider? _ownedFiles;
    private readonly ILogger<IiifImageServer> _logger;
    private readonly DecodedImageCache _decoded;
    private readonly MemoryCache? _tiles;
    private readonly ConcurrencyLimiter _limiter;

    /// <summary>Called by the service container.</summary>
    public IiifImageServer(IOptions<ImageServerOptions> options, IHostEnvironment environment, ILogger<IiifImageServer> logger)
    {
        Options = options.Value;
        Options.Validate();
        _logger = logger;
        _files = Options.Files ?? (_ownedFiles = new PhysicalFileProvider(Path.GetFullPath(Options.Folder!, environment.ContentRootPath)));
        _decoded = new DecodedImageCache(Options.DecodedMemoryLimit);
        _tiles = Options.TileMemoryLimit == 0 ? null : new MemoryCache(new MemoryCacheOptions { SizeLimit = Options.TileMemoryLimit });
        _limiter = new ConcurrencyLimiter(new ConcurrencyLimiterOptions
        {
            PermitLimit = Options.MaxConcurrentRequests,
            QueueLimit = Options.MaxWaitingRequests,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        });
    }

    internal ImageServerOptions Options { get; }

    internal DecodedImageCache Decoded => _decoded;

    /// <inheritdoc />
    public void Dispose()
    {
        _limiter.Dispose();
        _tiles?.Dispose();
        _decoded.Dispose();
        _ownedFiles?.Dispose();
    }

    /// <summary>Gets the size of an image in pixels; null if there is no such image, or if it can't be served.</summary>
    /// <param name="identifier">Path inside the folder with <c>/</c> between the parts, such as <c>book/page1.jpg</c>.</param>
    public ImageSize? GetSize(string identifier)
    {
        try
        {
            return Find(identifier).Size;
        }
        catch (ImageApiException)
        {
            return null;
        }
    }

    /// <exception cref="ImageApiException">There is no such image, or it can't be served.</exception>
    internal SourceImage Find(string identifier)
    {
        var file = IsAllowed(identifier) ? _files.GetFileInfo(identifier) : null;
        if (file is not { Exists: true, IsDirectory: false }) throw new ImageApiException(StatusCodes.Status404NotFound, "There is no such image.");

        var version = $"{file.Length}|{file.LastModified.UtcTicks}|{identifier}";
        var image = _tiles?.Get<SourceImage>(version);
        if (image is null)
        {
            image = ReadHeader(file, version, identifier);
            _tiles?.Set(version, image, new MemoryCacheEntryOptions { Size = 1024 });
        }

        return image;
    }

    /// <exception cref="ImageApiException">The server is busy, or the image is damaged.</exception>
    internal async Task<byte[]> RenderAsync(SourceImage image, ImageRequest request, CancellationToken cancellationToken)
    {
        var key = (image.Version, request);
        if (_tiles?.Get<byte[]>(key) is { } finished) return finished;

        using var permit = await _limiter.AcquireAsync(1, cancellationToken);
        if (!permit.IsAcquired) throw new ImageApiException(StatusCodes.Status503ServiceUnavailable, "The server is busy.");

        try
        {
            var factor = ImageRenderer.SelectFactor(request);
            using var lease = await _decoded.GetAsync($"{factor}|{image.Version}", DecodedImage.GetPeakBytes(image.EncodedSize, image.Format, factor), () => Decode(image, factor), cancellationToken);
            var result = await Task.Run(() => ImageRenderer.Render(lease.Image, image.EncodedSize, image.Origin, request, Options.EncodingQuality), CancellationToken.None);
            _tiles?.Set(key, result, new MemoryCacheEntryOptions { Size = result.Length });
            return result;
        }
        catch (Exception exception) when (IsReadError(exception))
        {
            _logger.LogError(exception, "The image {File} can't be read", image.File.PhysicalPath ?? image.File.Name);
            throw Unreadable(exception);
        }
    }

    /// <summary>Changes whenever the answer could be different.</summary>
    internal string GetEntityTag(SourceImage image, string answer)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{image.Version}|{Options.EncodingQuality}|{typeof(IiifImageServer).Assembly.ManifestModule.ModuleVersionId}|{answer}"));
        return $"\"{Convert.ToHexString(hash, 0, 16)}\"";
    }

    /// <summary>
    ///     The file provider already stays inside its folder. This also gives every image only one name, and keeps out names with
    ///     a special meaning on Windows, such as <c>C:</c> or <c>file.jpg:stream</c>.
    /// </summary>
    private static bool IsAllowed(string identifier)
    {
        return Extensions.Contains(Path.GetExtension(identifier), StringComparer.OrdinalIgnoreCase)
               && !identifier.Any(x => x is '\\' or ':' || char.IsControl(x))
               && identifier.Split('/').All(x => x.Length > 0 && !x.StartsWith('.') && x[^1] is not ('.' or ' '));
    }

    private static DecodedImage Decode(SourceImage image, int factor)
    {
        using var stream = image.File.CreateReadStream();
        return DecodedImage.Decode(stream, image.EncodedSize, factor);
    }

    private SourceImage ReadHeader(IFileInfo file, string version, string identifier)
    {
        ImageSize size;
        SKEncodedImageFormat format;
        SKEncodedOrigin origin;
        try
        {
            using var stream = file.CreateReadStream();
            using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("This isn't an image that SkiaSharp can read.");
            size = new ImageSize(codec.Info.Width, codec.Info.Height);
            format = codec.EncodedFormat;
            origin = codec.EncodedOrigin;
        }
        catch (Exception exception) when (IsReadError(exception))
        {
            _logger.LogError(exception, "The image {Identifier} can't be read", identifier);
            throw Unreadable(exception);
        }

        var needed = DecodedImage.GetPeakBytes(size, format, 1);
        if (needed <= Options.DecodedMemoryLimit) return new SourceImage(file, version, size, format, origin);

        _logger.LogError("The image {Identifier} needs {Needed} bytes of memory, which is more than {Option}", identifier, needed, nameof(ImageServerOptions.DecodedMemoryLimit));
        throw new ImageApiException(StatusCodes.Status500InternalServerError, "The image is too large for this server.");
    }

    private static bool IsReadError(Exception exception)
    {
        return exception is IOException or InvalidDataException or UnauthorizedAccessException or InsufficientMemoryException;
    }

    private static ImageApiException Unreadable(Exception exception)
    {
        return new ImageApiException(StatusCodes.Status500InternalServerError, "The image can't be read.", exception);
    }
}
