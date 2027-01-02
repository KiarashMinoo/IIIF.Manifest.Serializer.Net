using IIIF.Manifests.Serializer.Shared.Trackable.AdditionalProperties;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Shared.Trackable.Core;
using IIIF.Manifests.Serializer.Shared.Trackable.Objects;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using TrackableObject = IIIF.Manifests.Serializer.Shared.Trackable.Core.TrackableObject;

namespace IIIF.Manifests.Serializer;

/// <summary>
///     Low-level JSON helpers (language-map building/reading, required-property lookups, @-prefix
///     renaming) shared across every other <c>IiifSerializer</c> partial file.
/// </summary>
public static partial class IiifSerializer
{
    private static JToken BuildDescriptionLanguageMapToken(IEnumerable<Description> descriptions)
    {
        var map = new JObject();
        foreach (var group in descriptions.GroupBy(x => x.Language ?? "none")) map[group.Key] = new JArray(group.Select(x => x.Value));

        return map;
    }

    private static JToken BuildLabelLanguageMapToken(IEnumerable<Label> labels)
    {
        var map = new JObject();
        foreach (var group in labels.GroupBy(x => x.Language ?? "none")) map[group.Key] = new JArray(group.Select(x => x.Value));

        return map;
    }

    private static List<Description> ReadDescriptions(JToken? token)
    {
        if (token is JObject languageMap)
            return languageMap.Properties()
                .SelectMany(prop => (prop.Value.Type == JTokenType.Array ? prop.Value.Values<string>() : [(string?)prop.Value])
                    .OfType<string>()
                    .Select(value => prop.Name == "none" ? new Description(value) : new Description(value).SetLanguage(prop.Name)))
                .ToList();

        if (token is JArray array) return array.Values<string>().OfType<string>().Select(x => new Description(x)).ToList();

        var stringValue = (string?)token;
        return string.IsNullOrWhiteSpace(stringValue) ? [] : [new Description(stringValue)];
    }

    private static IReadOnlyCollection<Label> ReadLabels(JToken? token)
    {
        if (token is JObject languageMap)
            return languageMap.Properties()
                .SelectMany(prop => (prop.Value.Type == JTokenType.Array ? prop.Value.Values<string>() : [(string?)prop.Value])
                    .OfType<string>()
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => prop.Name == "none" ? new Label(x) : new Label(x, prop.Name)))
                .ToList();

        if (token is JArray array) return array.Values<string>().OfType<string>().Select(x => new Label(x)).ToList();

        var value = (string?)token;
        return string.IsNullOrWhiteSpace(value) ? [] : [new Label(value)];
    }

    // A missing label stays missing, so that saving doesn't invent one. IiifValidator reports it where it is required.
    private static void WriteV3Label(JObject obj, IReadOnlyCollection<Label> labels)
    {
        if (labels.Count > 0) obj["label"] = BuildLabelLanguageMapToken(labels);
    }

    private static IEnumerable<string> ReadStringArray(JToken? token)
    {
        return token switch
        {
            JArray array => array.Values<string>().OfType<string>().Where(x => !string.IsNullOrWhiteSpace(x)),
            _ when !string.IsNullOrWhiteSpace((string?)token) => [(string)token!],
            _ => []
        };
    }

    private static string ReadRequiredString(JObject obj, string name)
    {
        return (string?)obj[name] ?? throw new JsonSerializationException($"Required property '{name}' is missing.");
    }

    private static void Rename(JObject obj, string oldName, string newName)
    {
        if (obj[oldName] is not null)
        {
            obj[newName] = obj[oldName];
            obj.Remove(oldName);
        }
    }

    /// <summary>
    ///     Writes every property an extension package (navPlace, TextGranularity, ...) attached via
    ///     the additional-properties mechanism (<see cref="IAdditionalPropertiesSupport{T}" />) back
    ///     into the V3 <paramref name="obj" /> being built. The hand-rolled V3 writer builds its
    ///     <see cref="JObject" /> field-by-field rather than going through Newtonsoft's automatic
    ///     property serialization, so it never reaches the <c>[JsonExtensionData]</c> bridge that
    ///     makes extension data survive a plain <c>JsonConvert.SerializeObject</c> call - without
    ///     this, an extension property set via e.g. <c>SetNavPlace</c>/<c>SetTextGranularity</c>
    ///     would silently vanish from <see cref="IiifSerializer" />'s V3 output. Safe by
    ///     construction: only <c>IsAdditional</c>-flagged <see cref="ElementDescriptor" /> entries
    ///     are written, and no core-modeled property is ever marked additional.
    /// </summary>
    private static void WriteV3AdditionalProperties(TrackableObject node, JObject obj)
    {
        foreach (var kvp in node.ElementDescriptors.Where(x => x.Value.IsAdditional))
        {
            var isV3Only = kvp.Key.StartsWith(TrackableObject.V3OnlyPrefix, StringComparison.Ordinal);
            var name = isV3Only ? kvp.Key.Substring(TrackableObject.V3OnlyPrefix.Length) : kvp.Key;

            // What a typed property wrote is newer than the JSON that was read.
            if (isV3Only && name != BaseItemContextName && obj[name] is not null) continue;

            obj[name] = kvp.Value.Value is JToken token ? token : JToken.FromObject(kvp.Value.Value!, JsonSerializer.Create(TrackableObject.JsonSerializerSettings));
        }
    }

    private const string BaseItemContextName = "@context";

    // Names that 2.x doesn't have, or has with another shape. Whatever else isn't known could be valid in any version.
    private static readonly HashSet<string> V3OnlyNames =
    [
        "accompanyingCanvas", "annotations", "behavior", "body", "homepage", "items", "label", "logo", "metadata", "partOf", "placeholderCanvas", "provider",
        "rendering", "requiredStatement", "rights", "seeAlso", "service", "services", "start", "summary", "supplementary", "target", "thumbnail"
    ];

    /// <summary>
    ///     Keeps the properties of <paramref name="obj" /> that the caller has no typed property for, so that saving a document
    ///     doesn't remove them. 2.x has always done that through <c>[JsonExtensionData]</c>.
    /// </summary>
    /// <param name="obj">The JSON that <paramref name="node" /> was read from.</param>
    /// <param name="node">The object that keeps the properties.</param>
    /// <param name="known">The names of the properties that the caller reads.</param>
    private static void ReadV3UnknownProperties(JObject obj, TrackableObject node, params string[] known)
    {
        foreach (var property in obj.Properties().Where(x => x.Value.Type != JTokenType.Null && !x.Name.StartsWith("@", StringComparison.Ordinal) && !known.Contains(x.Name)))
        {
            if (node.ElementDescriptors.ContainsKey(property.Name)) continue;

            // The generic serialization would write a name that it has a property for twice.
            var isV3Only = V3OnlyNames.Contains(property.Name)
                           || (TrackableObject.JsonSerializerSettings.ContractResolver!.ResolveContract(node.GetType()) is JsonObjectContract contract
                               && contract.Properties.Any(x => !x.Ignored && x.PropertyName == property.Name));
            KeepV3Json(node, property.Name, property.Value, isV3Only);
        }
    }

    private static void KeepV3Json(TrackableObject node, string name, JToken value, bool isV3Only = true)
    {
        node.ElementDescriptors[isV3Only ? TrackableObject.V3OnlyPrefix + name : name] = new ElementDescriptor(value, true);
    }

    private static JToken? GetKeptV3Json(TrackableObject node, string name)
    {
        return node.ElementDescriptors.TryGetValue(TrackableObject.V3OnlyPrefix + name, out var descriptor) ? descriptor.Value as JToken : null;
    }

    // The contexts of extensions define what their properties mean.
    private static void ReadV3Context(JObject obj, TrackableObject node)
    {
        if (obj[BaseItemContextName] is JArray { Count: > 1 } contexts) KeepV3Json(node, BaseItemContextName, contexts);
    }

    /// <summary>Reads a property that refers to a resource by its address or contains it, such as <c>first</c>.</summary>
    private static string? ReadV3Link(JObject obj, TrackableObject node, string name)
    {
        if (obj[name] is not JObject linked) return obj[name] is JValue value ? (string?)value : null;

        KeepV3Json(node, name, linked);
        return (string?)linked["id"];
    }

    private static void WriteV3Link(JObject obj, TrackableObject node, string name, string? id)
    {
        if (id is null) return;

        obj[name] = GetKeptV3Json(node, name) is JObject linked && (string?)linked["id"] == id ? linked : id;
    }

    /// <summary>Reads a list of objects. A single one without the array, which the specification requires, is accepted.</summary>
    private static IEnumerable<JObject> ReadObjects(JToken? token)
    {
        return token switch
        {
            JArray array => array.OfType<JObject>(),
            JObject obj => [obj],
            _ => []
        };
    }

    /// <summary>The 3.0 name of a type that can come from 2.x, where it has a prefix.</summary>
    private static string V3TypeName(string? type, string defaultType)
    {
        if (string.IsNullOrWhiteSpace(type)) return defaultType;

        var name = type.Substring(type.IndexOf(':') + 1);
        return name == "MovingImage" ? "Video" : name;
    }

    /// <summary>
    ///     The read-side counterpart of <see cref="WriteV3AdditionalProperties" />:
    ///     if <paramref name="key" /> is present on <paramref name="obj" />, stores it as a raw,
    ///     additional-flagged <see cref="ElementDescriptor" /> so the corresponding extension
    ///     package's getter (e.g. <c>NavPlace</c>/<c>TextGranularity</c>) can read it back via
    ///     lazy on-first-access conversion, the same as if it had arrived through the
    ///     <c>[JsonExtensionData]</c> bridge. <see cref="ReadV3UnknownProperties" /> does this for
    ///     everything else.
    /// </summary>
    private static void ReadV3AdditionalProperty(JObject obj, TrackableObject node, string key)
    {
        if (obj[key] is { } token) node.ElementDescriptors[key] = new ElementDescriptor(token, true);
    }
}