using IIIF.Manifests.Serializer.Properties;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer;

/// <summary>
///     Read/write for the two small "image-shaped" descriptive resources (<see cref="Thumbnail" />,
///     <see cref="Logo" />) - both are id/format/height/width plus an optional embedded Image API
///     service, just attached to different parent properties (<c>thumbnail</c> on any BaseNode,
///     <c>logo</c> only on <see cref="Provider" />).
/// </summary>
public static partial class IiifSerializer
{
    private static JObject WriteV3Thumbnail(Thumbnail thumbnail)
    {
        var obj = new JObject { ["id"] = thumbnail.Id, ["type"] = V3TypeName(thumbnail.Type, "Image") };
        if (thumbnail.Format is not null) obj["format"] = thumbnail.Format;

        if (thumbnail.Height is not null) obj["height"] = thumbnail.Height.Value;

        if (thumbnail.Width is not null) obj["width"] = thumbnail.Width.Value;

        var services = thumbnail.Service.Select(WriteV3EmbeddedResourceService).ToList();
        if (services.Count > 0) obj["service"] = new JArray(services);

        WriteV3AdditionalProperties(thumbnail, obj);

        return obj;
    }

    private static Thumbnail ReadV3Thumbnail(JObject obj)
    {
        var thumbnail = new Thumbnail(ReadRequiredString(obj, "id"));
        if ((string?)obj["format"] is { } format) thumbnail.SetFormat(format);

        if ((int?)obj["height"] is { } height) thumbnail.SetHeight(height);

        if ((int?)obj["width"] is { } width) thumbnail.SetWidth(width);

        foreach (var serviceObj in ReadObjects(obj["service"]))
            if (ReadV3Service(serviceObj) is { } service)
                thumbnail.AddService(service);

        if ((string?)obj["type"] is { } type and not "Image") thumbnail.SetType(type);

        ReadV3UnknownProperties(obj, thumbnail, "id", "type", "format", "height", "width", "service");

        return thumbnail;
    }

    private static JObject WriteV3Logo(Logo logo)
    {
        var obj = new JObject { ["id"] = logo.Id, ["type"] = V3TypeName(logo.Type, "Image") };
        if (logo.Format is not null) obj["format"] = logo.Format;

        if (logo.Height is not null) obj["height"] = logo.Height.Value;

        if (logo.Width is not null) obj["width"] = logo.Width.Value;

        var services = logo.Service.Select(WriteV3EmbeddedResourceService).ToList();
        if (services.Count > 0) obj["service"] = new JArray(services);

        WriteV3AdditionalProperties(logo, obj);

        return obj;
    }

    private static Logo ReadV3Logo(JObject obj)
    {
        var logo = new Logo(ReadRequiredString(obj, "id"));
        if ((string?)obj["format"] is { } format) logo.SetFormat(format);

        if ((int?)obj["height"] is { } height) logo.SetHeight(height);

        if ((int?)obj["width"] is { } width) logo.SetWidth(width);

        foreach (var serviceObj in ReadObjects(obj["service"]))
            if (ReadV3Service(serviceObj) is { } service)
                logo.AddService(service);

        if ((string?)obj["type"] is { } type and not "Image") logo.SetType(type);

        ReadV3UnknownProperties(obj, logo, "id", "type", "format", "height", "width", "service");

        return logo;
    }
}