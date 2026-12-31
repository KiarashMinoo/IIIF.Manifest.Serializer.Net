namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Whether the user may see a resource.
/// </summary>
public enum AccessStatus
{
    /// <summary>The resource can be shown.</summary>
    Granted,

    /// <summary>Only a lesser version can be shown, e.g. a smaller or watermarked one.</summary>
    Reduced,

    /// <summary>Nothing can be shown.</summary>
    Denied
}
