using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Shared.Selectors;

/// <summary>A selector that this library has no type for, such as <c>TextQuoteSelector</c>. It is written back unchanged.</summary>
public sealed class UnknownSelector : ISelector
{
    private readonly JObject _json;

    /// <summary>Creates the selector from its JSON, which is copied.</summary>
    public UnknownSelector(JObject json)
    {
        if (json is null) throw new ArgumentNullException(nameof(json));

        _json = (JObject)json.DeepClone();
    }

    /// <summary>The <c>type</c> of the selector; empty if it has none.</summary>
    public string Type => _json["type"] is JValue { Type: JTokenType.String } type ? (string)type! : string.Empty;

    /// <summary>Returns a copy of the JSON of the selector.</summary>
    public JObject ToJson()
    {
        return (JObject)_json.DeepClone();
    }
}
