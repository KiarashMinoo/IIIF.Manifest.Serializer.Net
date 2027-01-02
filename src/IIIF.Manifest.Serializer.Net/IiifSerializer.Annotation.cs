using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Audio.Resource;
using IIIF.Manifests.Serializer.Nodes.Contents.Choice;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Nodes.Contents.Textual.Resource;
using IIIF.Manifests.Serializer.Nodes.Contents.Video.Resource;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Shared.Content.Resources;
using IIIF.Manifests.Serializer.Shared.Selectors;
using IIIF.Manifests.Serializer.Shared.Service;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using AnnotationNode = IIIF.Manifests.Serializer.Nodes.Contents.Annotation.Annotation;
using TrackableObject = IIIF.Manifests.Serializer.Shared.Trackable.Core.TrackableObject;

namespace IIIF.Manifests.Serializer;

/// <summary>
///     Write/read logic for AnnotationPage, Annotation, and the polymorphic Annotation-body resource
///     dispatch (Image/Sound/Video/TextualBody/Choice/SpecificResource/extension types via
///     <see cref="ResourceTypeRegistry" />).
/// </summary>
public static partial class IiifSerializer
{
    // Who or what made an annotation or its body, when, and under which terms (W3C Web Annotation Data Model).
    // Kept as raw additional properties, because creator and generator can be a URI, an object, or an array.
    private static readonly string[] ProvenanceProperties =
        ["creator", "created", "generator", "generated", "modified", "audience", "rights", "canonical", "via"];

    private static JObject WriteV3AnnotationPageReference(AnnotationPage page)
    {
        // Per spec, a Canvas's "annotations" entries may be either a bare {id,type} external
        // reference OR a fully embedded AnnotationPage - most cookbook recipes with a secondary
        // commenting/tagging/supplementing page (0019/0021/0045/0074/0103/0135/0139/0219/0258/
        // 0261/0266/0326/0346/0377/0464, among others) embed it directly; only a few (0269/0306)
        // deliberately model the external-reference form (no items on the AnnotationPage object).
        var obj = WriteV3AnnotationPage(page);
        if (!page.Items.OfType<AnnotationNode>().Any()) obj.Remove("items");

        return obj;
    }

    private static JObject WriteV3AnnotationPage(AnnotationPage page)
    {
        var obj = new JObject
        {
            ["id"] = page.Id,
            ["type"] = "AnnotationPage"
        };

        WriteV3Label(obj, page.Label);
        WriteV3Behavior(page, obj);

        obj["items"] = new JArray(page.Items.OfType<AnnotationNode>().Select((annotation, index) => WriteV3Annotation(annotation, $"{page.Id}/annotation/{index + 1}")));

        WriteV3Link(obj, page, "next", page.Next);
        WriteV3Link(obj, page, "prev", page.Prev);

        WriteV3NodeExtras(page, obj);

        return obj;
    }

    private static JObject WriteV3Annotation(AnnotationNode annotation, string defaultId)
    {
        var obj = new JObject
        {
            // 2.x doesn't require an id.
            ["id"] = string.IsNullOrWhiteSpace(annotation.Id) ? defaultId : annotation.Id,
            ["type"] = "Annotation",
            ["motivation"] = annotation.Motivations.Count == 1
                ? NormalizeMotivation(annotation.Motivation)
                : new JArray(annotation.Motivations.Select(NormalizeMotivation)),
            ["body"] = annotation.Bodies.Count switch
            {
                0 => null,
                1 => WriteV3Resource(annotation.Body),
                _ => new JArray(annotation.Bodies.Select(WriteV3Resource))
            },
            ["target"] = JToken.FromObject(annotation.Targets.Count == 1 ? annotation.Target : annotation.Targets, JsonSerializer.Create(TrackableObject.JsonSerializerSettings))
        };

        if (annotation.Bodies.Count == 0) obj.Remove("body");

        if (annotation.Stylesheet is not null) obj["stylesheet"] = annotation.Stylesheet;

        if (annotation.TimeMode is not null) obj["timeMode"] = annotation.TimeMode.Value;

        WriteV3AdditionalProperties(annotation, obj);

        return obj;
    }

    private static JToken WriteV3Resource(IBaseResource resource)
    {
        if (resource is BaseResource { IsAddressOnly: true } address) return address.Id;

        if (resource is SpecificResource specificResource)
        {
            // Recurse so the nested Source gets the same @id/@type-stripping treatment (e.g. an
            // embedded ImageResource, which is still BaseItem-shaped/@-prefixed internally) -
            // JObject.FromObject below only ever normalizes the outermost resource.
            var specificObj = new JObject { ["type"] = "SpecificResource" };
            if (specificResource.Id is not null) specificObj["id"] = specificResource.Id;

            specificObj["source"] = WriteV3Resource(specificResource.Source);
            if (specificResource.StyleClass is not null) specificObj["styleClass"] = specificResource.StyleClass;

            if (specificResource.Selectors.Count > 0)
                specificObj["selector"] = JToken.FromObject(specificResource.Selectors.Count == 1 ? specificResource.Selector! : specificResource.Selectors,
                    JsonSerializer.Create(TrackableObject.JsonSerializerSettings));

            WriteV3AdditionalProperties(specificResource, specificObj);

            return specificObj;
        }

        if (resource is Choice choice)
        {
            // Same reasoning as SpecificResource above: recurse per item so a BaseItem-shaped
            // alternative (e.g. an embedded ImageResource) gets its @id/@type stripped too.
            var choiceObj = new JObject
            {
                ["type"] = "Choice",
                ["items"] = new JArray(choice.Items.Select(WriteV3Resource))
            };

            WriteV3AdditionalProperties(choice, choiceObj);

            return choiceObj;
        }

        if (resource is ImageResource { Type: "oa:Choice" or "oa:SpecificResource" } legacy && ConvertV2Resource(legacy) is { } converted) return converted;

        var token = JObject.FromObject(resource, JsonSerializer.Create(TrackableObject.JsonSerializerSettings));
        Rename(token, "@id", "id");
        token.Remove("@context");
        token.Remove("@type");
        token["type"] = resource.Type?.Value switch
        {
            "dctypes:Image" => "Image",
            "dctypes:Sound" => "Sound",
            "dctypes:MovingImage" => "Video",
            var type when !string.IsNullOrWhiteSpace(type) => type,
            _ => "ContentResource"
        };

        // BaseResource<T>.Label goes through ObjectArrayJsonConverter + Label's own
        // ValuableItemJsonConverter (the 2.x shape) via the generic JObject.FromObject above,
        // never the language-map shape the V3 spec requires - rebuild it the same way
        // WriteV3Manifest/WriteV3Canvas do for their own labels (cookbook recipes 0033-choice/
        // 0434-choice-av put a label on each Choice item, e.g. "Natural Light" vs "X-Ray").
        if (token["label"] is { } labelToken && labelToken.Type != JTokenType.Null)
        {
            var labels = (labelToken is JArray ? labelToken : new JArray(labelToken)).Select(x => x.ToObject<Label>()).OfType<Label>()
                .Where(x => !string.IsNullOrWhiteSpace(x.Value)).ToList();
            token.Remove("label");
            if (labels.Count > 0) token["label"] = BuildLabelLanguageMapToken(labels);
        }

        // Same reasoning as label above: BaseItem.Service goes through ObjectArrayJsonConverter,
        // which collapses a single service to a bare object and leaves its @id/@context/@type
        // unnormalized - but per spec, an embedded Image API "service" is always an array of
        // clean id/type objects (seen in nearly every recipe with an IIIF Image service).
        token.Remove("service");
        var resourceServices = resource.Service.Select(WriteV3EmbeddedResourceService).ToList();
        if (resourceServices.Count > 0) token["service"] = new JArray(resourceServices);

        if (resource is TrackableObject node) WriteV3AdditionalProperties(node, token);

        return token;
    }

    // 2.x keeps the parts of these in properties that 3.0 doesn't have.
    private static JObject? ConvertV2Resource(ImageResource resource)
    {
        JToken? Part(string name) => resource.ElementDescriptors.TryGetValue(name, out var descriptor) ? descriptor.Value as JToken : null;

        // An alternative can itself be a part of an image, and the other way round.
        static JToken? Convert(JObject obj) =>
            ((string?)obj["@type"] is "oa:Choice" or "oa:SpecificResource" ? obj.ToObject<ImageResource>() : obj.ToObject<IBaseResource>()) is { } part ? WriteV3Resource(part) : null;

        if (resource.Type == "oa:Choice")
        {
            var items = ReadObjects(Part("default")).Concat(ReadObjects(Part("item"))).Select(Convert).OfType<JToken>().ToList();
            return items.Count > 0 ? WithAdditionalProperties(new JObject { ["type"] = "Choice", ["items"] = new JArray(items) }) : null;
        }

        if (Part("full") is not JObject full || Convert(full) is not { } source) return null;

        var obj = new JObject { ["type"] = "SpecificResource", ["source"] = source };
        if (!string.IsNullOrWhiteSpace(resource.Id)) obj["id"] = resource.Id;
        if (resource.ElementDescriptors.TryGetValue("style", out var style) && style.Value?.ToString() is { Length: > 0 } styleClass) obj["styleClass"] = styleClass;

        var selectors = ReadObjects(Part("selector")).SelectMany(GetV2Selectors).Select(ConvertV2Selector).ToList();
        if (selectors.Count > 0) obj["selector"] = selectors.Count == 1 ? selectors[0] : new JArray(selectors);

        return WithAdditionalProperties(obj);

        JObject WithAdditionalProperties(JObject converted)
        {
            var all = new JObject();
            WriteV3AdditionalProperties(resource, all);
            foreach (var property in all.Properties().Where(x => !converted.ContainsKey(x.Name) && x.Name is not ("default" or "item" or "full" or "selector" or "style")))
                converted[property.Name] = property.Value;

            return converted;
        }
    }

    // Several selectors for the same part are a choice in 2.x, and a list in 3.0.
    private static IEnumerable<JObject> GetV2Selectors(JObject selector)
    {
        return ReadStringArray(selector["@type"]).Contains("oa:Choice")
            ? ReadObjects(selector["default"]).Concat(ReadObjects(selector["item"])).SelectMany(GetV2Selectors)
            : [selector];
    }

    private static JObject ConvertV2Selector(JObject selector)
    {
        var obj = (JObject)selector.DeepClone();
        obj.Remove(BaseItemContextName);

        // An SVG can have two types, one of which only says that it is embedded as text.
        var types = ReadStringArray(obj["@type"]).Select(x => V3TypeName(x, string.Empty)).ToList();
        obj.Remove("@type");
        obj["type"] = types.FirstOrDefault(x => x != "ContentAsText") ?? "SvgSelector";
        Rename(obj, "@id", "id");
        Rename(obj, "chars", "value");
        return obj;
    }

    private static AnnotationPage ReadV3AnnotationPage(JObject obj, Canvas canvas, string? defaultId = null)
    {
        var page = new AnnotationPage((string?)obj["id"] ?? defaultId ?? ReadRequiredString(obj, "id")).SetLabel(ReadLabels(obj["label"]));
        ReadV3Behavior(obj, page);

        foreach (var itemObj in ReadObjects(obj["items"])) page.AddItem(ReadV3Annotation(canvas, itemObj));

        if (ReadV3Link(obj, page, "next") is { } next) page.SetNext(next);

        if (ReadV3Link(obj, page, "prev") is { } prev) page.SetPrev(prev);

        ReadV3NodeExtras(obj, page, "items", "next", "prev");

        return page;
    }

    private static AnnotationNode ReadV3Annotation(Canvas canvas, JObject obj)
    {
        var bodies = obj["body"] is JArray bodyArray ? bodyArray.AsEnumerable() : [obj["body"] ?? JValue.CreateNull()];

        var annotationId = ReadRequiredString(obj, "id");
        var motivations = ReadStringArray(obj["motivation"]).DefaultIfEmpty("painting").ToList();

        var resources = bodies.Select(ReadV3AnnotationResource).OfType<IBaseResource>().ToList();

        var targetToken = obj["target"];
        var targets = targetToken is JArray targetArray
            ? targetArray.Select(t => t.ToObject<AnnotationTarget>()!).ToList()
            : [targetToken?.ToObject<AnnotationTarget>() ?? new AnnotationTarget(canvas.Id)];

        var annotation = (resources.Count > 0 ? new AnnotationNode(annotationId, resources[0], targets[0]) : new AnnotationNode(annotationId, targets[0])).SetMotivation(motivations[0]);
        foreach (var extraMotivation in motivations.Skip(1)) annotation.AddMotivation(extraMotivation);

        foreach (var extraBody in resources.Skip(1)) annotation.AddBody(extraBody);

        foreach (var extraTarget in targets.Skip(1)) annotation.AddTarget(extraTarget);

        // A style sheet can also be embedded as an object, which is kept with the unknown properties.
        if (obj["stylesheet"] is JValue { Type: JTokenType.String } stylesheetUri && (string?)stylesheetUri is { } stylesheet) annotation.SetStylesheet(stylesheet);

        if ((string?)obj["timeMode"] is { } timeMode) annotation.SetTimeMode(new TimeMode(timeMode));

        // textGranularity (extensions/IIIF.Manifest.Serializer.Net.TextGranularity) - see
        // WriteV3AdditionalProperties/ReadV3AdditionalProperty's doc comments in
        // IiifSerializer.Helpers.cs for why the key is hardcoded here rather than referenced from
        // the extension assembly.
        ReadV3AdditionalProperty(obj, annotation, "textGranularity");
        foreach (var key in ProvenanceProperties) ReadV3AdditionalProperty(obj, annotation, key);

        ReadV3UnknownProperties(obj, annotation, "id", "type", "motivation", "body", "target", annotation.Stylesheet is null ? "" : "stylesheet", "timeMode");

        return annotation;
    }

    private static IBaseResource? ReadV3AnnotationResource(JToken token)
    {
        // A body, or the source of a SpecificResource, can be just the address of a resource.
        if (token is JValue { Type: JTokenType.String } address) return string.IsNullOrWhiteSpace((string?)address) ? null : new BaseResource((string)address!);

        if (token is not JObject body) return null;

        var resource = BuildV3AnnotationResource(body, out var known);
        if (resource is TrackableObject node)
        {
            // A type from the registry may have read the property itself.
            foreach (var key in ProvenanceProperties.Append("purpose").Where(key => !node.ElementDescriptors.ContainsKey(key)))
                ReadV3AdditionalProperty(body, node, key);

            if (known is not null) ReadV3UnknownProperties(body, node, known);
        }

        return resource;
    }

    /// <param name="body">The JSON of the body.</param>
    /// <param name="known">The properties that were read; <c>null</c> for a type from the registry, which reads all it needs.</param>
    private static IBaseResource? BuildV3AnnotationResource(JObject body, out string[]? known)
    {
        switch ((string?)body["type"])
        {
            case "SpecificResource":
                known = ["type", "id", "source", "selector", "styleClass"];
                if (body["source"] is not { } sourceToken || ReadV3AnnotationResource(sourceToken) is not { } source) return null;

                var specificResource = new SpecificResource(source);
                if ((string?)body["id"] is { } specificId) specificResource.SetId(specificId);

                if ((string?)body["styleClass"] is { } styleClass) specificResource.SetStyleClass(styleClass);

                foreach (var selector in SelectorJsonConverter.ReadAll(body["selector"], JsonSerializer.CreateDefault())) specificResource.AddSelector(selector);

                return specificResource;
            case "TextualBody":
                known = ["type", "value", "format", "language"];
                return BuildTextualBody(body);
            case "Choice":
                known = ["type", "items"];
                return new Choice(ReadObjectsOrAddresses(body["items"]).Select(ReadV3AnnotationResource).OfType<IBaseResource>().ToList());
        }

        var format = (string?)body["format"] ?? string.Empty;
        var bodyId = (string?)body["id"] ?? string.Empty;
        var labels = ReadLabels(body["label"]);

        var services = ReadObjects(body["service"]).Select(ReadV3Service).OfType<IBaseService>().ToList();

        known = ["id", "type", "format", "label", "service"];
        switch ((string?)body["type"])
        {
            case "Image":
                known = [.. known, "height", "width"];
                var image = new ImageResource(bodyId, format).SetLabel(labels).AddServices(services);
                if ((int?)body["height"] is { } height) image.SetHeight(height);
                if ((int?)body["width"] is { } width) image.SetWidth(width);
                return image;
            case "Sound":
                known = [.. known, "duration"];
                var audio = new AudioResource(bodyId, format).SetLabel(labels).AddServices(services);
                if ((double?)body["duration"] is { } duration) audio.SetDuration(duration);
                return audio;
            case "Video":
                known = [.. known, "height", "width", "duration"];
                return BuildVideoResource(bodyId, format, body).SetLabel(labels).AddServices(services);
            case null:
                return null;
            case var type when ResourceTypeRegistry.TryCreate(type, body) is { } registered:
                known = null;
                return registered;
            case var type:
                // Also a reference to another resource (e.g. a Canvas/Manifest - cookbook recipe
                // 0022-linking-with-a-hotspot links to a whole Canvas, not an image/text body).
                var other = new BaseResource(bodyId, type).SetLabel(labels).AddServices(services);
                if (format.Length > 0) other.SetFormat(format);
                return other;
        }
    }

    private static IEnumerable<JToken> ReadObjectsOrAddresses(JToken? token)
    {
        return token is JArray array ? array : token is null ? [] : [token];
    }

    private static TResource AddServices<TResource>(this TResource resource, IEnumerable<IBaseService> services) where TResource : BaseItem<TResource>
    {
        foreach (var service in services) resource.AddService(service);

        return resource;
    }

    private static TextualBody BuildTextualBody(JObject body)
    {
        var textualBody = new TextualBody((string?)body["value"] ?? string.Empty);
        if ((string?)body["format"] is { } bodyFormat) textualBody.SetFormat(bodyFormat);

        if ((string?)body["language"] is { } bodyLanguage) textualBody.SetLanguage(bodyLanguage);

        return textualBody;
    }

    private static VideoResource BuildVideoResource(string bodyId, string format, JObject body)
    {
        var videoResource = new VideoResource(bodyId, format);
        if ((int?)body["height"] is { } videoHeight) videoResource.SetHeight(videoHeight);
        if ((int?)body["width"] is { } videoWidth) videoResource.SetWidth(videoWidth);
        if ((double?)body["duration"] is { } videoDuration) videoResource.SetDuration(videoDuration);
        return videoResource;
    }

    private static string NormalizeMotivation(string motivation)
    {
        return motivation.StartsWith("sc:", StringComparison.Ordinal) ? motivation.Substring(3) : motivation;
    }
}