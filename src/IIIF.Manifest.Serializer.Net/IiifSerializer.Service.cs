using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Shared.Service;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrackableObject = IIIF.Manifests.Serializer.Shared.Trackable.Core.TrackableObject;

namespace IIIF.Manifests.Serializer;

public static partial class IiifSerializer
{
    private static JObject WriteV3Service(IBaseService service)
    {
        // Nothing is known about its properties, not even whether "id" is the right name.
        if (service is UnknownService unknown) return unknown.ToJson();

        var token = JObject.FromObject(service, JsonSerializer.Create(TrackableObject.JsonSerializerSettings));
        if (service is TrackableObject node && GetKeptV3Json(node, "@id") is not null) return token;

        Rename(token, "@id", "id");
        Rename(token, "@type", "type");
        return token;
    }

    /// <summary>
    ///     Same as <see cref="WriteV3Service" /> but additionally strips "@context" - unlike a
    ///     top-level Manifest.Services entry (which may legitimately declare its own context per
    ///     Milestone 9), a service embedded inline on a content resource (e.g. an Image API service on
    ///     a painting body) never carries one in any real cookbook recipe.
    /// </summary>
    private static JObject WriteV3EmbeddedResourceService(IBaseService service)
    {
        var token = WriteV3Service(service);
        if (service is UnknownService or Service { IsUnidentified: true }) return token;

        token.Remove("@context");
        return token;
    }

    private static IBaseService? ReadV3Service(JObject obj)
    {
        // A V3 manifest's "services" array always writes id/type unprefixed (see WriteV3Service);
        // ServiceJsonConverter normalizes to whichever shape the detected leaf class needs, so no
        // renaming is required here.
        var service = obj.ToObject<IBaseService>();

        // Services of older specifications keep their own property names in 3.0, and their clients look for those.
        if (service is Service or AuthService1 && obj["@id"] is { } id) KeepV3Json((TrackableObject)service, "@id", id);

        return service;
    }
}