using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrackableObject = IIIF.Manifests.Serializer.Shared.Trackable.Core.TrackableObject;

namespace IIIF.Manifests.Serializer.Shared.Selectors;

/// <summary>
///     Dispatches a polymorphic <see cref="ISelector" /> to the correct concrete type by inspecting
///     <c>type</c>. Same recursion-guard need as <c>ServiceJsonConverter</c>/<c>BaseResourceJsonConverter</c>:
///     <see cref="ISelector" /> carries this converter so element-typed properties resolve it, but every
///     implementer inherits it too, so reading/writing a concrete leaf type must skip this converter
///     for the leaf type itself.
/// </summary>
public sealed class SelectorJsonConverter : JsonConverter<ISelector>
{
    private static readonly JsonSerializer LeafSerializer = JsonSerializer.Create(new JsonSerializerSettings
    {
        Formatting = TrackableObject.JsonSerializerSettings.Formatting,
        NullValueHandling = TrackableObject.JsonSerializerSettings.NullValueHandling,
        DefaultValueHandling = TrackableObject.JsonSerializerSettings.DefaultValueHandling,
        ReferenceLoopHandling = TrackableObject.JsonSerializerSettings.ReferenceLoopHandling,
        ContractResolver = new LeafContractResolver()
    });

    /// <summary>Reads the value of a <c>selector</c> property, which can be a single selector or an array of them.</summary>
    internal static IEnumerable<ISelector> ReadAll(JToken? token, JsonSerializer serializer)
    {
        return (token is JArray array ? array : new[] { token }.AsEnumerable()).Select(x => x?.ToObject<ISelector>(serializer)).OfType<ISelector>();
    }

    public override ISelector? ReadJson(JsonReader reader, Type objectType, ISelector? existingValue, bool hasExistingValue, JsonSerializer serializer)
    {
        if (reader.TokenType == JsonToken.Null) return null;

        var obj = JObject.Load(reader);
        return (string?)obj["type"] switch
        {
            "FragmentSelector" => obj.ToObject<FragmentSelector>(LeafSerializer),
            "PointSelector" => obj.ToObject<PointSelector>(LeafSerializer),
            "ImageApiSelector" => obj.ToObject<ImageApiSelector>(LeafSerializer),
            "SvgSelector" => obj.ToObject<SvgSelector>(LeafSerializer),
            _ => new UnknownSelector(obj)
        };
    }

    public override void WriteJson(JsonWriter writer, ISelector? value, JsonSerializer serializer)
    {
        if (value is null)
        {
            writer.WriteNull();
            return;
        }

        if (value is UnknownSelector unknown)
        {
            unknown.ToJson().WriteTo(writer);
            return;
        }

        LeafSerializer.Serialize(writer, value);
    }

    private sealed class LeafContractResolver : IIIFJsonContractResolver
    {
        protected override JsonConverter? ResolveContractConverter(Type objectType)
        {
            var converter = base.ResolveContractConverter(objectType);
            return converter is SelectorJsonConverter && objectType != typeof(ISelector) ? null : converter;
        }
    }
}