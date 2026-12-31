using IIIF.Manifests.Serializer.Properties;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Choices the Image API leaves to the client.
/// </summary>
public sealed record TileSourceOptions
{
    /// <summary>
    ///     Requested image format. Defaults to JPEG, the only format every compliance level must support.
    ///     Other formats aren't checked against what the service advertises.
    /// </summary>
    public ImageFormat Format { get; init; } = ImageFormat.Jpg;

    /// <summary>
    ///     Requested image quality. Defaults to <c>default</c>, the only quality every compliance level
    ///     must support.
    /// </summary>
    public ImageQuality Quality { get; init; } = ImageQuality.Default;

    /// <summary>
    ///     Tile edge length used when a service can cut arbitrary regions but doesn't list <c>tiles</c>.
    /// </summary>
    public int FallbackTileSize { get; init; } = 512;
}
