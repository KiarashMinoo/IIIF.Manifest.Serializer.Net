using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Properties;

/// <summary>
///     Writes a 2.x <c>startCanvas</c> as the bare Canvas URI the specification asks for. Also reads the object
///     form that earlier versions of this SDK wrote.
/// </summary>
public sealed class StartCanvasJsonConverter : JsonConverter<StartCanvas>
{
    public override void WriteJson(JsonWriter writer, StartCanvas? value, JsonSerializer serializer)
    {
        writer.WriteValue(value?.Id);
    }

    public override StartCanvas? ReadJson(JsonReader reader, Type objectType, StartCanvas? existingValue, bool hasExistingValue, JsonSerializer serializer)
    {
        var token = JToken.Load(reader);
        var id = (string?)(token is JObject obj ? obj["@id"] ?? obj["id"] : token);
        return id is null ? null : new StartCanvas(id);
    }
}
