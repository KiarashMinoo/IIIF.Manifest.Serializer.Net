namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     What a <see cref="PanZoomController" /> is doing.
/// </summary>
public enum PanZoomPhase
{
    /// <summary>At rest.</summary>
    Idle,

    /// <summary>Following a drag, pinch, or similar gesture.</summary>
    Interacting,

    /// <summary>Moving on by inertia after a gesture was released.</summary>
    Coasting
}
