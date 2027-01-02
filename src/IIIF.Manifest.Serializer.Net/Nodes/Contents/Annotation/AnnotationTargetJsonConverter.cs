using IIIF.Manifests.Serializer.Shared.Selectors;
using IIIF.Manifests.Serializer.Shared.Trackable.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Nodes.Contents.Annotation;

/// <summary>
///     Reads/writes the polymorphic <see cref="AnnotationTarget" /> shape: a bare URI string, a typed
///     resource reference (optionally with a single <c>partOf</c>), or a full SpecificResource wrapping
///     a <see cref="ISelector" /> and/or a <c>styleClass</c> (recipe 0045-css).
/// </summary>
public sealed class AnnotationTargetJsonConverter : JsonConverter<AnnotationTarget>
{
    private const string PartOfName = "partOf";
    private const string SourcePrefix = "source/";

    public override void WriteJson(JsonWriter writer, AnnotationTarget? value, JsonSerializer serializer)
    {
        if (value is null)
        {
            writer.WriteNull();
            return;
        }

        var outer = KeptProperties(value, string.Empty).ToList();
        if (value.Selector is null && value.StyleClass is null && value.SpecificResourceId is null && outer.Count == 0)
        {
            WriteResourceReference(writer, value);
            return;
        }

        writer.WriteStartObject();
        if (value.SpecificResourceId is not null)
        {
            writer.WritePropertyName("id");
            writer.WriteValue(value.SpecificResourceId);
        }

        writer.WritePropertyName("type");
        writer.WriteValue("SpecificResource");
        writer.WritePropertyName("source");
        WriteResourceReference(writer, value);

        if (value.StyleClass is not null)
        {
            writer.WritePropertyName("styleClass");
            writer.WriteValue(value.StyleClass);
        }

        if (value.Selector is not null)
        {
            writer.WritePropertyName("selector");
            if (value.Selectors.Count == 1) serializer.Serialize(writer, value.Selector);
            else serializer.Serialize(writer, value.Selectors);
        }

        WriteProperties(writer, outer);

        writer.WriteEndObject();
    }

    private static void WriteResourceReference(JsonWriter writer, AnnotationTarget target)
    {
        var (id, type) = (target.SourceId, target.SourceType);
        (string? Id, string? Type) partOf = (target.PartOfId, target.PartOfType);
        var kept = KeptProperties(target, SourcePrefix).ToList();
        if (type is null && partOf.Id is null && kept.Count == 0)
        {
            writer.WriteValue(id);
            return;
        }

        writer.WriteStartObject();
        writer.WritePropertyName("id");
        writer.WriteValue(id);
        if (type is not null)
        {
            writer.WritePropertyName("type");
            writer.WriteValue(type);
        }

        if (partOf.Id is not null)
        {
            var original = kept.FirstOrDefault(x => x.Key == PartOfName).Value as JArray;
            writer.WritePropertyName(PartOfName);
            if (original is not null && (string?)original[0]["id"] == partOf.Id)
            {
                original.WriteTo(writer);
            }
            else
            {
                writer.WriteStartArray();
                writer.WriteStartObject();
                writer.WritePropertyName("id");
                writer.WriteValue(partOf.Id);
                writer.WritePropertyName("type");
                writer.WriteValue(partOf.Type ?? "Manifest");
                writer.WriteEndObject();
                writer.WriteEndArray();
            }
        }

        WriteProperties(writer, kept.Where(x => x.Key != PartOfName));
        writer.WriteEndObject();
    }

    // Everything that the target has no property for, both of the SpecificResource and of its source.
    private static void Keep(AnnotationTarget target, JObject obj, string prefix, params string[] known)
    {
        foreach (var property in obj.Properties().Where(x => x.Value.Type != JTokenType.Null && !known.Contains(x.Name)))
            target.ElementDescriptors[prefix + property.Name] = new ElementDescriptor(property.Value, true);
    }

    private static IEnumerable<KeyValuePair<string, JToken>> KeptProperties(AnnotationTarget target, string prefix)
    {
        return target.ElementDescriptors
            .Where(x => x.Value.IsAdditional && x.Value.Value is JToken && x.Key.StartsWith(SourcePrefix, StringComparison.Ordinal) == (prefix == SourcePrefix))
            .Select(x => new KeyValuePair<string, JToken>(x.Key.Substring(prefix.Length), (JToken)x.Value.Value!));
    }

    private static void WriteProperties(JsonWriter writer, IEnumerable<KeyValuePair<string, JToken>> properties)
    {
        foreach (var property in properties)
        {
            writer.WritePropertyName(property.Key);
            property.Value.WriteTo(writer);
        }
    }

    public override AnnotationTarget? ReadJson(JsonReader reader, Type objectType, AnnotationTarget? existingValue, bool hasExistingValue, JsonSerializer serializer)
    {
        var token = JToken.Load(reader);

        if (token.Type == JTokenType.Null) return null;

        if (token.Type == JTokenType.String) return new AnnotationTarget(token.ToString());

        var obj = (JObject)token;
        if ((string?)obj["type"] == "SpecificResource")
        {
            var target = ReadResourceReference(obj["source"]);
            if ((string?)obj["id"] is { } specificResourceId) target.SetSpecificResourceId(specificResourceId);

            if ((string?)obj["styleClass"] is { } styleClass) target.SetStyleClass(styleClass);

            foreach (var selector in SelectorJsonConverter.ReadAll(obj["selector"], serializer)) target.AddSelector(selector);

            Keep(target, obj, string.Empty, "id", "type", "source", "styleClass", "selector");

            return target;
        }

        return ReadResourceReference(obj);
    }

    private static AnnotationTarget ReadResourceReference(JToken? token)
    {
        if (token is null || token.Type == JTokenType.Null) throw new JsonSerializationException("Annotation target is missing a resource reference.");

        if (token.Type == JTokenType.String) return new AnnotationTarget(token.ToString());

        var obj = (JObject)token;
        var id = (string?)obj["id"] ?? throw new JsonSerializationException("Annotation target resource is missing an id.");
        var target = new AnnotationTarget(id, (string?)obj["type"]);

        var containers = obj[PartOfName] is JObject single ? [single] : obj[PartOfName]?.OfType<JObject>().ToList() ?? [];
        if (containers.Count > 0) target.SetPartOf((string?)containers[0]["id"] ?? string.Empty, (string?)containers[0]["type"] ?? "Manifest");

        Keep(target, obj, SourcePrefix, "id", "type", PartOfName);
        if (containers.Count > 1 || containers.Any(x => x.Properties().Any(y => y.Name is not ("id" or "type"))))
            target.ElementDescriptors[SourcePrefix + PartOfName] = new ElementDescriptor(new JArray(containers), true);

        return target;
    }
}