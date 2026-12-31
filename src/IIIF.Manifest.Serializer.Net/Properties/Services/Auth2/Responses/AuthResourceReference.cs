using IIIF.Manifests.Serializer.Attributes;
using IIIF.Manifests.Serializer.Helpers;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Shared.Service;
using IIIF.Manifests.Serializer.Shared.Trackable.Objects;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Properties.Services.Auth2.Responses;

/// <summary>
///     A resource reference (<c>id</c> and <c>type</c>, optionally <c>label</c> and <c>service</c>), used by
///     <see cref="AuthProbeResult2" /> for its optional <c>substitute</c> and <c>location</c> fields.
/// </summary>
[AuthAPI("2.0")]
public sealed class AuthResourceReference : TrackableObject<AuthResourceReference>
{
    public const string IdJName = "id";
    public const string TypeJName = "type";
    public const string LabelJName = "label";
    public const string ServiceJName = "service";

    /// <summary>
    ///     Parameterless constructor for materialization by EF Core (or other reflection-based ORMs) - not for
    ///     application code, which should always go through the other constructor overloads.
    /// </summary>
    private AuthResourceReference()
    {
    }

    [JsonConstructor]
    public AuthResourceReference(string id, string type)
    {
        Id = id;
        Type = type;
    }

    [JsonProperty(IdJName)]
    public string Id
    {
        get => GetElementValue(x => x.Id)!;
        private set => SetElementValue(value);
    }

    [JsonProperty(TypeJName)]
    public string Type
    {
        get => GetElementValue(x => x.Type)!;
        private set => SetElementValue(value);
    }

    /// <summary>Name to show when the user can choose between substitutes.</summary>
    [JsonProperty(LabelJName)]
    [JsonConverter(typeof(LanguageMapJsonConverter))]
    public IReadOnlyCollection<Label> Label
    {
        get => GetElementValue(x => x.Label);
        private set => SetElementValue(value);
    }

    /// <summary>
    ///     Services of the resource, e.g. its Image API service, or a probe service of its own when it is
    ///     access-controlled as well.
    /// </summary>
    [JsonProperty(ServiceJName)]
    [JsonConverter(typeof(ObjectArrayJsonConverter))]
    public IReadOnlyCollection<IBaseService> Service
    {
        get => GetElementValue(x => x.Service);
        private set => SetElementValue(value);
    }

    public AuthResourceReference SetLabel(string label)
    {
        return SetElementValue(x => x.Label, (IReadOnlyCollection<Label>)[new Label(label)]);
    }

    public AuthResourceReference AddService(IBaseService service)
    {
        return SetElementValue(x => x.Service, collection => collection.With(service));
    }
}
