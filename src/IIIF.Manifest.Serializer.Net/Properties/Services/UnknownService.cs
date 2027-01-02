using IIIF.Manifests.Serializer.Shared.Service;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Properties.Services;

/// <summary>
///     A service that this library neither knows nor can read as a <see cref="Service" />. It keeps the JSON of the service
///     and writes it back unchanged, also in another version of the Presentation API.
/// </summary>
public sealed class UnknownService : IBaseService
{
    private readonly JObject _json;

    /// <summary>Creates the service from its JSON, which is copied.</summary>
    public UnknownService(JObject json)
    {
        if (json is null) throw new ArgumentNullException(nameof(json));

        _json = (JObject)json.DeepClone();
    }

    /// <summary>The <c>id</c> or <c>@id</c> of the service, if it has one.</summary>
    public string? Id => GetText("id") ?? GetText("@id");

    /// <summary>The <c>type</c> or <c>@type</c> of the service, if it has one.</summary>
    public string? Type => GetText("type") ?? GetText("@type");

    /// <summary>The <c>profile</c> of the service; empty if it has none, or one that isn't a text.</summary>
    public string Profile => GetText(IBaseService.ProfileJName) ?? string.Empty;

    /// <summary>Returns a copy of the JSON of the service.</summary>
    public JObject ToJson()
    {
        return (JObject)_json.DeepClone();
    }

    private string? GetText(string name)
    {
        return _json[name] is JValue { Type: JTokenType.String } value ? (string?)value : null;
    }
}
