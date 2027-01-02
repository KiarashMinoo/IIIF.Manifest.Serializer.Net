namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     What a scale bar says.
/// </summary>
/// <param name="Value">The real length, a round number.</param>
/// <param name="Unit">"mm", "cm", "m", or "in".</param>
/// <param name="Pixels">How long that is on screen at the moment, in pixels.</param>
public readonly record struct ScaleBarLength(double Value, string Unit, double Pixels);
