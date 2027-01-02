namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     The real size of what a canvas shows.
/// </summary>
/// <param name="Width">Width in <paramref name="Unit" />.</param>
/// <param name="Height">Height in <paramref name="Unit" />.</param>
/// <param name="Unit">The unit of both lengths.</param>
public readonly record struct PhysicalSize(double Width, double Height, PhysicalUnit Unit)
{
    /// <summary>Converts the size to another unit.</summary>
    public PhysicalSize ConvertTo(PhysicalUnit unit)
    {
        var factor = Unit.Millimeters / unit.Millimeters;
        return new PhysicalSize(Width * factor, Height * factor, unit);
    }
}
