using System.Net.Http;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Properties.Services.Auth2;
using IIIF.Manifests.Serializer.Properties.Services.Auth2.Responses;
using IIIF.Manifests.Serializer.Shared.Service;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Creates tile sources for images that may be restricted, or for what the server offers instead.
/// </summary>
internal sealed class RestrictedImageResolver(ContentAuthenticator authenticator, TileSourceOptions? options)
{
    public Task<ResolvedImage> ResolveAsync(CanvasImage image, PixelSize fileSize)
    {
        return ResolveAsync(new Target(image.Resource.Id, image.Service, image.Resource.Service), fileSize, []);
    }

    private async Task<ResolvedImage> ResolveAsync(Target target, PixelSize fileSize, HashSet<string> visited)
    {
        // The Auth services can be next to the image service or inside it.
        var services = target.Services.Concat(target.ImageService?.Service ?? []).Where(x => x is AuthProbeService2 or AuthService1).ToList();
        var hasProbe = services.OfType<AuthProbeService2>().Any();
        visited.Add(target.Url);

        if (hasProbe || target.ImageService is null)
        {
            var access = await authenticator.CheckAccessAsync(target.Url, services).ConfigureAwait(false);
            if (access.Status != AccessStatus.Granted || access.Location is not null) return await FollowAsync(access, fileSize, visited).ConfigureAwait(false);
        }

        var granted = services.Count > 0 ? ContentAccess.Granted : null;
        if (target.ImageService is not { } service) return new ResolvedImage(ImageTileSource.FromImageFile(target.Url, fileSize), granted);

        // With Auth 1.0, only a request for info.json shows whether the image is accessible.
        if ((hasProbe || services.Count == 0) && !TileSourceResolver.RequiresInfoJson(service))
            return new ResolvedImage(ImageTileSource.FromService(service, options), granted);

        var document = await authenticator.GetDocumentAsync(TileSourceResolver.GetInfoJsonUrl(service), hasProbe ? [] : services, CancellationToken.None).ConfigureAwait(false);
        if (document.Content is null || document.Access.Location is not null) return await FollowAsync(document.Access, fileSize, visited).ConfigureAwait(false);

        return new ResolvedImage(ImageTileSource.FromInfoJson(document.Content, options), document.IsProtected ? document.Access : granted);
    }

    private async Task<ResolvedImage> FollowAsync(ContentAccess access, PixelSize fileSize, HashSet<string> visited)
    {
        if (access.Location is { } location)
        {
            var moved = await ResolveReferenceAsync(location, fileSize, visited).ConfigureAwait(false);
            return moved is null ? new ResolvedImage(null, access with { Status = AccessStatus.Denied }) : moved with { Access = moved.Access ?? ContentAccess.Granted };
        }

        // A substitute can be restricted itself, and then has prompts of its own.
        foreach (var substitute in access.Substitutes)
        {
            ResolvedImage? resolved;
            try
            {
                resolved = await ResolveReferenceAsync(substitute, fileSize, visited).ConfigureAwait(false);
            }
            catch (HttpRequestException)
            {
                continue; // the prompts for the original are worth more than an error about its substitute
            }

            if (resolved?.Access is { } own) access = access.Merge(own);
            if (resolved?.Source is not null) return resolved with { Access = access with { Status = AccessStatus.Reduced } };
        }

        return new ResolvedImage(null, access with { Status = AccessStatus.Denied });
    }

    /// <summary>Returns null for something that isn't an image, or was already tried.</summary>
    private async Task<ResolvedImage?> ResolveReferenceAsync(AuthResourceReference reference, PixelSize fileSize, HashSet<string> visited)
    {
        var service = ImageServiceDescriptor.FindImageService(reference.Service);
        if (service is null && reference.Type?.StartsWith("ImageService", StringComparison.Ordinal) == true) service = new Service(string.Empty, reference.Id, string.Empty);
        if ((service is null && reference.Type != "Image") || visited.Contains(reference.Id)) return null;

        return await ResolveAsync(new Target(reference.Id, service, reference.Service), fileSize, visited).ConfigureAwait(false);
    }

    private sealed record Target(string Url, Service? ImageService, IReadOnlyCollection<IBaseService> Services);
}
