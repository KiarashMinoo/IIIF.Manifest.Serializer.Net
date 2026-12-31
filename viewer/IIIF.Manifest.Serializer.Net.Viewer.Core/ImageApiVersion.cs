namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Major version of the IIIF Image API a service speaks. It decides the canonical size syntax used in
///     image request URLs.
/// </summary>
public enum ImageApiVersion
{
    /// <summary>Image API 2.0 and 2.1: <c>w,</c> sizes and the <c>full</c> size keyword.</summary>
    V2 = 2,

    /// <summary>Image API 3.0: <c>w,h</c> sizes and the <c>max</c> size keyword.</summary>
    V3 = 3
}
