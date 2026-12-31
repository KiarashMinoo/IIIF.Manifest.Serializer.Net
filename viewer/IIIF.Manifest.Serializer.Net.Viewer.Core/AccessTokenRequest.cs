using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Properties.Services.Auth2.Responses;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     A request to an access token service.
/// </summary>
public sealed class AccessTokenRequest
{
    private readonly bool _isAuth1;

    internal AccessTokenRequest(AccessService service, string origin)
    {
        _isAuth1 = service.IsAuth1;
        MessageId = Guid.NewGuid().ToString("N");
        Url = WebAddress.AddParameters(service.TokenUrl, ("messageId", MessageId), ("origin", origin));
        JsonUrl = _isAuth1 ? service.TokenUrl : null;
    }

    /// <summary>The page to load in a hidden frame. It posts the token to the page around it.</summary>
    public string Url { get; }

    /// <summary>
    ///     With Auth 1.0, a URL that returns the message as plain JSON to a GET request with the user's cookies, so
    ///     that no frame is needed. An error comes with a status code like 401 and must be returned as well. Null
    ///     with Auth 2.0, which has no such URL.
    /// </summary>
    public string? JsonUrl { get; }

    /// <summary>Identifies the response among other messages.</summary>
    public string MessageId { get; }

    /// <summary>Whether a posted message, given as JSON, is the response to this request.</summary>
    public bool IsResponse(string message)
    {
        return LenientJson.TryRead<AuthAccessToken2>(message)?.MessageId == MessageId;
    }

    internal AccessTokenResponse ReadResponse(string message)
    {
        var token = LenientJson.TryRead<AuthAccessToken2>(message);
        // Only plain JSON from an Auth 1.0 service comes without an id.
        if (token is null || (token.MessageId != MessageId && !(_isAuth1 && token.MessageId is null))) return new AccessTokenResponse();
        if (!string.IsNullOrEmpty(token.AccessToken)) return new AccessTokenResponse { Token = token.AccessToken, ExpiresIn = token.ExpiresIn };

        if (_isAuth1)
        {
            var error = LenientJson.TryRead<AuthAccessTokenError1>(message);
            return new AccessTokenResponse { Error = error?.Error, Note = AccessService.ToLabels(error?.Description) };
        }

        var error2 = LenientJson.TryRead<AuthAccessTokenError2>(message);
        return new AccessTokenResponse { Error = error2?.Profile, Heading = error2?.Heading ?? [], Note = error2?.Note ?? [] };
    }
}
