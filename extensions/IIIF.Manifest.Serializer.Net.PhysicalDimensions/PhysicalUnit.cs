using System.Diagnostics.CodeAnalysis;
using IIIF.Manifests.Serializer.Shared.ValuableItem;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     The units that the Physical Dimensions service allows.
/// </summary>
[JsonConverter(typeof(ValuableItemJsonConverter<PhysicalUnit>))]
public sealed class PhysicalUnit : ValuableItem<PhysicalUnit>
{
    /// <summary>Millimeters.</summary>
    public static readonly PhysicalUnit Millimeter = new("mm", 1);

    /// <summary>Centimeters.</summary>
    public static readonly PhysicalUnit Centimeter = new("cm", 10);

    /// <summary>Inches.</summary>
    public static readonly PhysicalUnit Inch = new("in", 25.4);

    private PhysicalUnit(string value, double millimeters) : base(value)
    {
        Millimeters = millimeters;
    }

    /// <summary>Length of one unit in millimeters.</summary>
    public double Millimeters { get; }

    /// <summary>Finds the unit with this name, e.g. "mm". Upper and lower case are the same.</summary>
    /// <returns>False if the service doesn't allow such a unit.</returns>
    public static bool TryParse(string? value, [MaybeNullWhen(false)] out PhysicalUnit result)
    {
        result = value?.Trim().ToLowerInvariant() switch
        {
            "mm" => Millimeter,
            "cm" => Centimeter,
            "in" => Inch,
            _ => null
        };
        return result is not null;
    }
}
