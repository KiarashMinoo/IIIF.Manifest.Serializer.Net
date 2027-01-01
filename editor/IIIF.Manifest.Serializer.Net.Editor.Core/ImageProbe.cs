using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>Asks an IIIF image service about an image, so that it can be added to a document.</summary>
public sealed class ImageProbe(IImageInfoProvider infoProvider)
{
    private const string InfoJson = "/info.json";

    private readonly IImageInfoProvider _infoProvider = infoProvider ?? throw new ArgumentNullException(nameof(infoProvider));

    /// <summary>Fetches the <c>info.json</c> of an image.</summary>
    /// <param name="url">The URL of the image service or of its <c>info.json</c>, as entered by the user.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="ArgumentException">It isn't an http or https URL.</exception>
    /// <exception cref="InvalidDataException">There is something else at the URL, e.g. a web page or a plain image.</exception>
    /// <exception cref="NotSupportedException">The service uses Image API 1.x.</exception>
    /// <remarks>Failed requests throw what the <see cref="IImageInfoProvider" /> throws.</remarks>
    public async Task<NewImage> ProbeAsync(string url, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("Enter an http or https URL.", nameof(url));

        var address = uri.AbsoluteUri.Split('#', '?')[0].TrimEnd('/');
        if (!address.EndsWith(InfoJson, StringComparison.OrdinalIgnoreCase)) address += InfoJson;

        var json = await _infoProvider.GetInfoJsonAsync(address, cancellationToken).ConfigureAwait(false);
        try
        {
            var service = Service.FromInfoJson(json);
            if (string.IsNullOrEmpty(service.Profile)) throw new InvalidDataException("It has no profile.");

            return NewImage.FromService(service, ImageTileSource.FromService(service).Version!.Value);
        }
        catch (Exception exception) when (exception is not (NotSupportedException or OutOfMemoryException))
        {
            // The JSON library and the model throw all kinds of exceptions for content they don't expect.
            throw new InvalidDataException($"'{address}' doesn't describe an IIIF image.", exception);
        }
    }
}
