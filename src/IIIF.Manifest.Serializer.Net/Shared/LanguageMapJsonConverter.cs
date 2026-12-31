using IIIF.Manifests.Serializer.Properties;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Shared;

/// <summary>
///     Reads/writes an <see cref="IReadOnlyCollection{Label}" /> as a proper IIIF language map
///     (<c>{"en": ["..."]}</c>, with <c>none</c> for labels without a language) rather than the bare-string/array shape <see cref="ObjectArrayJsonConverter" />
///     produces for <c>BaseNode.Label</c> (that bare shape only becomes a real language map when passed
///     through <c>IiifSerializer</c>'s hand-built V3 writer). Auth 2.0's label-shaped fields
///     (label/heading/note/confirmLabel/errorHeading/errorNote) are embedded services, not top-level
///     Manifest/Canvas/etc. containers, so they never go through that writer and need to be spec-correct
///     on their own. Reads leniently: accepts a full language map, a bare array, or a bare string.
/// </summary>
public sealed class LanguageMapJsonConverter : JsonConverter<IReadOnlyCollection<Label>>
{
    private const string NoLanguage = "none";

    public override void WriteJson(JsonWriter writer, IReadOnlyCollection<Label>? value, JsonSerializer serializer)
    {
        var labels = value?.Where(x => !string.IsNullOrWhiteSpace(x.Value)).ToList() ?? [];
        if (labels.Count == 0)
        {
            writer.WriteNull();
            return;
        }

        writer.WriteStartObject();
        foreach (var group in labels.GroupBy(x => x.Language ?? NoLanguage))
        {
            writer.WritePropertyName(group.Key);
            writer.WriteStartArray();
            foreach (var label in group) writer.WriteValue(label.Value);

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    public override IReadOnlyCollection<Label>? ReadJson(JsonReader reader, Type objectType, IReadOnlyCollection<Label>? existingValue, bool hasExistingValue, JsonSerializer serializer)
    {
        var token = JToken.Load(reader);

        return token.Type switch
        {
            JTokenType.Null => null,
            JTokenType.String => [new Label(token.ToString())],
            JTokenType.Array => token.Select(v => new Label(v.ToString())).ToList(),
            JTokenType.Object => ((JObject)token).Properties()
                .SelectMany(p => (p.Value is JArray arr ? arr.Select(v => v.ToString()) : [p.Value.ToString()])
                    .Select(v => p.Name == NoLanguage ? new Label(v) : new Label(v, p.Name)))
                .ToList(),
            _ => null
        };
    }
}