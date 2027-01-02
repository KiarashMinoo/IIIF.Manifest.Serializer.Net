using IIIF.Manifests.Serializer.Properties;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Shared;

/// <summary>
///     Reads the 2.x <c>related</c> property, which is an address, an object with a label and a format, or a list of both, and
///     writes the address of the first one.
/// </summary>
internal sealed class RelatedJsonConverter : JsonConverter<IReadOnlyCollection<Homepage>>
{
    private static readonly ObjectArrayJsonConverter Reader = new();

    public override void WriteJson(JsonWriter writer, IReadOnlyCollection<Homepage>? value, JsonSerializer serializer)
    {
        writer.WriteValue(value?.FirstOrDefault()?.Id);
    }

    public override IReadOnlyCollection<Homepage> ReadJson(JsonReader reader, Type objectType, IReadOnlyCollection<Homepage>? existingValue, bool hasExistingValue, JsonSerializer serializer)
    {
        return (IReadOnlyCollection<Homepage>)Reader.ReadJson(reader, typeof(IReadOnlyCollection<Homepage>), null, serializer);
    }
}
