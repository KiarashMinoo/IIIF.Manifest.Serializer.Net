namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     IIIF Image API compliance level advertised by a service's <c>profile</c>.
/// </summary>
public enum ImageApiComplianceLevel
{
    /// <summary>Only the sizes and tiles the service lists are guaranteed to exist.</summary>
    Level0 = 0,

    /// <summary>Arbitrary pixel regions and sizes by width or height are supported.</summary>
    Level1 = 1,

    /// <summary>Everything in level 1, plus sizes by width and height, and more.</summary>
    Level2 = 2
}
