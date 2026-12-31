using IIIF.Manifests.Serializer.Attributes;
using IIIF.Manifests.Serializer.Shared.Trackable.Objects;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Properties.Services;

/// <summary>
///     The error an Auth API 1.0 access token service returns when it can't issue a token. The successful
///     response has the same properties as Auth 2.0's
///     <see cref="Auth2.Responses.AuthAccessToken2" />, but this one differs.
/// </summary>
[AuthAPI("1.0")]
public sealed class AuthAccessTokenError1 : TrackableObject<AuthAccessTokenError1>
{
    public const string ErrorJName = "error";
    public const string DescriptionJName = "description";
    public const string MessageIdJName = "messageId";

    public const string InvalidRequest = "invalidRequest";
    public const string MissingCredentials = "missingCredentials";
    public const string InvalidCredentials = "invalidCredentials";
    public const string InvalidOrigin = "invalidOrigin";
    public const string Unavailable = "unavailable";

    /// <summary>
    ///     Parameterless constructor for materialization by EF Core (or other reflection-based ORMs) - not for
    ///     application code, which should always go through the other constructor overloads.
    /// </summary>
    private AuthAccessTokenError1()
    {
    }

    [JsonConstructor]
    public AuthAccessTokenError1(string error)
    {
        Error = error;
    }

    [JsonProperty(ErrorJName)]
    public string Error
    {
        get => GetElementValue(x => x.Error)!;
        private set => SetElementValue(value);
    }

    [JsonProperty(DescriptionJName)]
    public string? Description
    {
        get => GetElementValue(x => x.Description);
        private set => SetElementValue(value);
    }

    /// <summary>The client's message id; absent when the service answers with plain JSON.</summary>
    [JsonProperty(MessageIdJName)]
    public string? MessageId
    {
        get => GetElementValue(x => x.MessageId);
        private set => SetElementValue(value);
    }

    public AuthAccessTokenError1 SetDescription(string description)
    {
        Description = description;
        return this;
    }

    public AuthAccessTokenError1 SetMessageId(string messageId)
    {
        MessageId = messageId;
        return this;
    }
}
