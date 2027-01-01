using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>What the editors call a resource.</summary>
internal static class ResourceText
{
    /// <summary>Returns the label of a resource, or something short if it has none.</summary>
    public static string Get(IReadOnlyCollection<Properties.Label> labels, IBaseItem item)
    {
        return LabelText.Get(labels) is { Length: > 0 } label ? label : Shorten(item.Id);
    }

    // The ids of a document begin alike, and Windows can only cut off the end of a text.
    private static string Shorten(string id)
    {
        var parts = id.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 2 ? id : string.Join('/', parts[^2..]);
    }
}
