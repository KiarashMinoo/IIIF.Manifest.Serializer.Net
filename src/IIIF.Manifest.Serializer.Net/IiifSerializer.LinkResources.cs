using IIIF.Manifests.Serializer.Properties;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer;

/// <summary>
///     Read/write for the three small "link-shaped" descriptive resources - <see cref="Rendering" />,
///     <see cref="Homepage" />, <see cref="SeeAlso" /> - each an id/label/format, with SeeAlso alone
///     adding a profile and a settable type (recipes 0053/0068/0234 use "Dataset").
/// </summary>
public static partial class IiifSerializer
{
    private static JObject WriteV3Rendering(Rendering rendering)
    {
        var obj = new JObject { ["id"] = rendering.Id, ["type"] = V3TypeName(rendering.Type, "Text") };
        WriteV3Label(obj, rendering.Labels);
        if (rendering.Format is not null) obj["format"] = rendering.Format;

        WriteV3AdditionalProperties(rendering, obj);

        return obj;
    }

    private static Rendering ReadV3Rendering(JObject obj)
    {
        var rendering = new Rendering(ReadRequiredString(obj, "id"), ReadLabels(obj["label"]));
        if ((string?)obj["format"] is { } format) rendering.SetFormat(format);

        if ((string?)obj["type"] is { } type and not "Text") rendering.SetType(type);

        ReadV3UnknownProperties(obj, rendering, "id", "type", "label", "format");

        return rendering;
    }

    private static JObject WriteV3Homepage(Homepage homepage)
    {
        var obj = new JObject { ["id"] = homepage.Id, ["type"] = V3TypeName(homepage.Type, "Text") };
        WriteV3Label(obj, homepage.Labels);

        if (homepage.Format is not null) obj["format"] = homepage.Format;

        WriteV3AdditionalProperties(homepage, obj);

        return obj;
    }

    private static Homepage ReadV3Homepage(JObject obj)
    {
        var homepage = new Homepage(ReadRequiredString(obj, "id")).SetLabels(ReadLabels(obj["label"]));
        if ((string?)obj["format"] is { } format) homepage.SetFormat(format);

        if ((string?)obj["type"] is { } type and not "Text") homepage.SetType(type);

        ReadV3UnknownProperties(obj, homepage, "id", "type", "label", "format");

        return homepage;
    }

    private static JObject WriteV3SeeAlso(SeeAlso seeAlso)
    {
        var obj = new JObject { ["id"] = seeAlso.Id, ["type"] = V3TypeName(seeAlso.Type, "Dataset") };
        WriteV3Label(obj, seeAlso.Labels);

        if (seeAlso.Format is not null) obj["format"] = seeAlso.Format;

        if (seeAlso.Profile is not null) obj["profile"] = seeAlso.Profile;

        WriteV3AdditionalProperties(seeAlso, obj);

        return obj;
    }

    private static SeeAlso ReadV3SeeAlso(JObject obj)
    {
        var seeAlso = new SeeAlso(ReadRequiredString(obj, "id"));
        if ((string?)obj["type"] is { } type) seeAlso.SetType(type);

        if ((string?)obj["format"] is { } format) seeAlso.SetFormat(format);

        if ((string?)obj["profile"] is { } profile) seeAlso.SetProfile(profile);

        ReadV3UnknownProperties(obj, seeAlso, "id", "type", "label", "format", "profile");

        return seeAlso.SetLabels(ReadLabels(obj["label"]));
    }
}