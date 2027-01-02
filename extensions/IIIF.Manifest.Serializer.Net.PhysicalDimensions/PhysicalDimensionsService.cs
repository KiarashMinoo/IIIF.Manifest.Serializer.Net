using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Shared.Service;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     The IIIF Physical Dimensions service: how large one unit of a canvas is in reality. See
///     https://iiif.io/api/annex/services/#physical-dimensions.
/// </summary>
public sealed class PhysicalDimensionsService : BaseItem<PhysicalDimensionsService>, IBaseService
{
    /// <summary>The context that the service has to declare.</summary>
    public const string PhysicalDimensionsContext = "http://iiif.io/api/annex/services/physdim/1/context.json";

    /// <summary>The profile that identifies the service.</summary>
    public const string PhysicalDimensionsProfile = "http://iiif.io/api/annex/services/physdim";

    public const string PhysicalScaleJName = "physicalScale";
    public const string PhysicalUnitsJName = "physicalUnits";

    /// <summary>Creates the service.</summary>
    /// <param name="physicalScale">What to multiply width and height of the canvas by to get the real size.</param>
    /// <param name="physicalUnits">The unit of the real size.</param>
    /// <exception cref="ArgumentOutOfRangeException">The scale isn't a positive number.</exception>
    public PhysicalDimensionsService(double physicalScale, PhysicalUnit physicalUnits)
    {
        if (!IsValidScale(physicalScale)) throw new ArgumentOutOfRangeException(nameof(physicalScale), physicalScale, "The physical scale must be a positive number.");

        SetContext(PhysicalDimensionsContext);
        SetElementValue(x => x.PhysicalScale, physicalScale);
        SetElementValue(x => x.PhysicalUnits, physicalUnits ?? throw new ArgumentNullException(nameof(physicalUnits)));
    }

    /// <summary>Creates the service with the address where it can be retrieved.</summary>
    /// <param name="id">The address of the service.</param>
    /// <param name="physicalScale">What to multiply width and height of the canvas by to get the real size.</param>
    /// <param name="physicalUnits">The unit of the real size.</param>
    /// <exception cref="ArgumentOutOfRangeException">The scale isn't a positive number.</exception>
    public PhysicalDimensionsService(string id, double physicalScale, PhysicalUnit physicalUnits) : this(physicalScale, physicalUnits)
    {
        SetElementValue(x => x.Id, id);
    }

    /// <summary>Always <see cref="PhysicalDimensionsProfile" />.</summary>
    [JsonProperty(IBaseService.ProfileJName)]
    public string Profile => PhysicalDimensionsProfile;

    /// <summary>What to multiply width and height of the canvas by to get the real size in <see cref="PhysicalUnits" />.</summary>
    [JsonProperty(PhysicalScaleJName)]
    public double PhysicalScale => GetElementValue(x => x.PhysicalScale);

    /// <summary>The unit of the real size.</summary>
    [JsonProperty(PhysicalUnitsJName)]
    public PhysicalUnit PhysicalUnits => GetElementValue(x => x.PhysicalUnits)!;

    /// <summary>Real length of one canvas unit, in millimeters.</summary>
    [JsonIgnore]
    public double MillimetersPerCanvasUnit => PhysicalScale * PhysicalUnits.Millimeters;

    internal static bool IsValidScale(double scale)
    {
        return scale > 0 && !double.IsInfinity(scale);
    }
}
