namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     Zoom limits and inertia of a <see cref="PanZoomController" />.
/// </summary>
public sealed record PanZoomOptions
{
    /// <summary>
    ///     Smallest scale, relative to the scale at which the content just fits the view. At the default of 1
    ///     the user can't zoom out further than that.
    /// </summary>
    public double MinScaleRelativeToFit { get; init; } = 1;

    /// <summary>
    ///     Largest scale, in screen pixels per content unit. Content so small that fitting it to the view takes
    ///     a larger scale can still be shown at that scale.
    /// </summary>
    public double MaxScale { get; init; } = 4;

    /// <summary>
    ///     How quickly inertia fades: the speed drops by a factor of e in 1/<c>Friction</c> seconds.
    /// </summary>
    public double Friction { get; init; } = 4;

    /// <summary>
    ///     Speed in screen pixels per second below which coasting ends, and below which releasing a gesture
    ///     doesn't start it. Use <see cref="double.PositiveInfinity" /> to turn inertia off.
    /// </summary>
    public double MinCoastingSpeed { get; init; } = 20;
}
