using IIIF.Manifests.Serializer.Properties;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     What an access token service answered. Without a token it is an error.
/// </summary>
internal sealed record AccessTokenResponse
{
    public string? Token { get; init; }

    public int? ExpiresIn { get; init; }

    public string? Error { get; init; }

    public IReadOnlyCollection<Label> Heading { get; init; } = [];

    public IReadOnlyCollection<Label> Note { get; init; } = [];
}
