using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Shared.Service;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Interprets the parts of a <see cref="Service" /> that differ between Image API versions.
/// </summary>
internal static class ImageServiceDescriptor
{
    private const string ImageApiPath = "/api/image/";

    /// <summary>
    ///     The core SDK reads any service it doesn't recognize as a <see cref="Service" />, so the CLR type
    ///     alone doesn't prove that something is an Image API service.
    /// </summary>
    public static bool IsImageService(Service service)
    {
        return ParseLevel(service.Profile) is not null || Identifiers(service).Any(x => x.Contains(ImageApiPath, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Finds the image service with the highest version; null if there is none.</summary>
    public static Service? FindImageService(IEnumerable<IBaseService> services)
    {
        return services.OfType<Service>().Where(IsImageService).OrderByDescending(GetVersion).FirstOrDefault();
    }

    /// <summary>
    ///     The profile and context URIs are checked before <c>type</c>: 2.x documents usually carry no type,
    ///     and the core SDK then reports its default, <c>ImageService3</c>.
    /// </summary>
    public static ImageApiVersion GetVersion(Service service)
    {
        foreach (var identifier in Identifiers(service))
        {
            if (identifier.Contains("/api/image/3/", StringComparison.OrdinalIgnoreCase)) return ImageApiVersion.V3;
            if (identifier.Contains("/api/image/2/", StringComparison.OrdinalIgnoreCase)) return ImageApiVersion.V2;
            if (identifier.Contains("/api/image/1", StringComparison.OrdinalIgnoreCase) || identifier.Contains("/image-api/1", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException($"Image service '{service.Id}' uses Image API 1.x; only 2.x and 3.0 are supported.");
        }

        return service.Type == "ImageService2" ? ImageApiVersion.V2 : ImageApiVersion.V3;
    }

    /// <summary>
    ///     An unknown profile is treated as level 0, so nothing is requested that the service didn't list.
    /// </summary>
    public static ImageApiComplianceLevel GetComplianceLevel(Service service)
    {
        return ParseLevel(service.Profile) ?? ImageApiComplianceLevel.Level0;
    }

    public static bool Supports(Service service, ImageFeature feature)
    {
        return service.ExtraFeatures.Any(x => string.Equals(x.Value, feature.Value, StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<string> Identifiers(Service service)
    {
        return new[] { service.Profile }.Concat(service.Context).Where(x => !string.IsNullOrEmpty(x));
    }

    private static ImageApiComplianceLevel? ParseLevel(string? profile)
    {
        if (profile is null) return null;
        if (profile.Contains("level2", StringComparison.OrdinalIgnoreCase)) return ImageApiComplianceLevel.Level2;
        if (profile.Contains("level1", StringComparison.OrdinalIgnoreCase)) return ImageApiComplianceLevel.Level1;
        if (profile.Contains("level0", StringComparison.OrdinalIgnoreCase)) return ImageApiComplianceLevel.Level0;
        return null;
    }
}
