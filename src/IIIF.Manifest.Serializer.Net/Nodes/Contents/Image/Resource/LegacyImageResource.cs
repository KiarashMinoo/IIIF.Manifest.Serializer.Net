using IIIF.Manifests.Serializer.Shared.Content.Resources;
using IIIF.Manifests.Serializer.Shared.Selectors;
using IIIF.Manifests.Serializer.Shared.Trackable.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ChoiceResource = IIIF.Manifests.Serializer.Nodes.Contents.Choice.Choice;

namespace IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;

/// <summary>
///     Turns the body of an annotation into the resource of a 2.x image. 2.x has its own shapes for a choice of images
///     (<c>oa:Choice</c>) and a part of an image (<c>oa:SpecificResource</c>). They become an <see cref="ImageResource" /> with
///     additional properties, which is also what reading them from 2.x gives.
/// </summary>
internal static class LegacyImageResource
{
    private const string AnnexContext = "http://iiif.io/api/annex/openannotation/context.json";

    /// <summary>Whether the body is an image, a part of one, or a choice with at least one.</summary>
    public static bool IsImage(IBaseResource? body)
    {
        return body switch
        {
            ImageResource => true,
            // Only images have this selector, so the source is one, although nothing else says so.
            SpecificResource part => IsImage(part.Source) || (part.Source is BaseResource && part.Selectors.OfType<ImageApiSelector>().Any()),
            ChoiceResource choice => choice.Items.Any(IsImage),
            _ => false
        };
    }

    /// <summary>Converts a body for which <see cref="IsImage" /> is true.</summary>
    public static ImageResource From(IBaseResource body)
    {
        switch (body)
        {
            case ImageResource image:
                return image;
            case SpecificResource part:
                var specific = Create(part, "oa:SpecificResource", part.Id);
                Keep(specific, "full", ToJson(part.Source));
                if (part.StyleClass is not null) Keep(specific, "style", part.StyleClass);
                if (part.Selectors.Count > 0) Keep(specific, "selector", ToAlternatives(part.Selectors.Select(ToJson).ToList()));
                return specific;
            // 2.x requires at least two alternatives.
            case ChoiceResource { Items.Count: 1 } choice:
                return From(choice.Items.First());
            case ChoiceResource choice:
                var alternatives = Create(choice, "oa:Choice", null);
                foreach (var property in ToAlternatives(choice.Items.Select(ToJson).ToList()).Properties().Where(x => x.Name != "@type"))
                    Keep(alternatives, property.Name, property.Value);
                return alternatives;
            default:
                throw new ArgumentException("The body is not an image.", nameof(body));
        }
    }

    private static ImageResource Create(TrackableObject body, string type, string? id)
    {
        var resource = new ImageResource(id ?? string.Empty, string.Empty).SetType(type);
        foreach (var (name, descriptor) in body.ElementDescriptors.Where(x => x.Value.IsAdditional))
            resource.ElementDescriptors[name] = new ElementDescriptor(descriptor.Value, true);

        return resource;
    }

    private static void Keep(ImageResource resource, string name, JToken value)
    {
        resource.ElementDescriptors[name] = new ElementDescriptor(value, true);
    }

    private static JObject ToAlternatives(IReadOnlyList<JObject> items)
    {
        return items.Count == 1 ? items[0] : new JObject { ["@type"] = "oa:Choice", ["default"] = items[0], ["item"] = new JArray(items.Skip(1)) };
    }

    private static JObject ToJson(IBaseResource resource)
    {
        var token = JToken.FromObject(IsImage(resource) ? From(resource) : resource, JsonSerializer.Create(TrackableObject.JsonSerializerSettings));
        return token as JObject ?? new JObject { ["@id"] = token };
    }

    private static JObject ToJson(ISelector selector)
    {
        var json = JObject.FromObject(selector, JsonSerializer.Create(TrackableObject.JsonSerializerSettings));
        var isIiif = selector.Type is "ImageApiSelector" or "PointSelector" or "AudioContentSelector" or "VisualContentSelector";
        var isSvg = selector.Type == "SvgSelector";

        var obj = new JObject();
        if (isIiif) obj["@context"] = AnnexContext;
        if (selector.Type.Length > 0) obj["@type"] = isSvg ? new JArray("oa:SvgSelector", "cnt:ContentAsText") : (isIiif ? "iiif:" : "oa:") + selector.Type;

        foreach (var property in json.Properties().Where(x => x.Name is not ("type" or "@context")))
            obj[property.Name switch { "id" => "@id", "value" when isSvg => "chars", _ => property.Name }] = property.Value;

        return obj;
    }
}
