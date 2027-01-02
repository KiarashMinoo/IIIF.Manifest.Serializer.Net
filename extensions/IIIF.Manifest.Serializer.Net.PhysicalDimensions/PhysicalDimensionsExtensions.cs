using IIIF.Manifests.Serializer.Helpers;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Shared.Service;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     Adds the Physical Dimensions service to canvases. It is stored among the other services of the canvas, so the
///     core SDK reads and writes it without knowing this package, and nothing has to be registered.
/// </summary>
public static class PhysicalDimensionsExtensions
{
    extension(Canvas canvas)
    {
        /// <summary>
        ///     The Physical Dimensions service of the canvas; null if there is none, or if its scale or unit is invalid.
        ///     For a canvas that was read from JSON this is a copy, so use
        ///     <see cref="SetPhysicalDimensions(Canvas, double, PhysicalUnit)" /> to change it.
        /// </summary>
        public PhysicalDimensionsService? PhysicalDimensions => canvas.Service.Select(Read).FirstOrDefault(x => x is not null);

        /// <summary>
        ///     The real size of what the canvas shows; null if it isn't known. If the image also shows something else, such
        ///     as a ruler or the background, that is included.
        /// </summary>
        public PhysicalSize? PhysicalSize => canvas.PhysicalDimensions is { } service && canvas is { Width: > 0 and var width, Height: > 0 and var height }
            ? new PhysicalSize(width * service.PhysicalScale, height * service.PhysicalScale, service.PhysicalUnits)
            : null;

        /// <summary>Says how large the canvas is in reality. Replaces what was set before; other services stay.</summary>
        public Canvas SetPhysicalDimensions(PhysicalDimensionsService service)
        {
            if (service is null) throw new ArgumentNullException(nameof(service));

            return canvas.SetService([.. canvas.Service.Where(x => !IsPhysicalDimensions(x)), service]);
        }

        /// <summary>Says how large the canvas is in reality. Replaces what was set before; other services stay.</summary>
        /// <param name="physicalScale">What to multiply width and height of the canvas by to get the real size.</param>
        /// <param name="physicalUnits">The unit of the real size.</param>
        public Canvas SetPhysicalDimensions(double physicalScale, PhysicalUnit physicalUnits)
        {
            return canvas.SetPhysicalDimensions(new PhysicalDimensionsService(physicalScale, physicalUnits));
        }

        /// <summary>Removes the Physical Dimensions service; other services stay.</summary>
        public Canvas RemovePhysicalDimensions()
        {
            return canvas.Service.Any(IsPhysicalDimensions) ? canvas.SetService([.. canvas.Service.Where(x => !IsPhysicalDimensions(x))]) : canvas;
        }
    }

    private static bool IsPhysicalDimensions(IBaseService service)
    {
        // Some documents have https, a version, or a slash at the end.
        return service is PhysicalDimensionsService || service.Profile?.Contains("/api/annex/services/physdim", StringComparison.OrdinalIgnoreCase) == true;
    }

    // The core SDK reads services it doesn't know as a Service and keeps their properties.
    private static PhysicalDimensionsService? Read(IBaseService service)
    {
        if (service is PhysicalDimensionsService known) return known;
        if (!IsPhysicalDimensions(service) || service is not Service unknown) return null;

        var json = JObject.FromObject(unknown);
        if (json[PhysicalDimensionsService.PhysicalScaleJName] is not JValue { Type: JTokenType.Float or JTokenType.Integer } scaleValue) return null;

        var scale = (double)scaleValue;
        if (!PhysicalDimensionsService.IsValidScale(scale)) return null;
        if (!PhysicalUnit.TryParse((string?)(json[PhysicalDimensionsService.PhysicalUnitsJName] as JValue), out var unit)) return null;

        return unknown.Id is { Length: > 0 } id ? new PhysicalDimensionsService(id, scale, unit) : new PhysicalDimensionsService(scale, unit);
    }
}
