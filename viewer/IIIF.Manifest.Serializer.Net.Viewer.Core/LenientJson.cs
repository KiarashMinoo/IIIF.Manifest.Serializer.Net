using IIIF.Manifests.Serializer.Shared.Trackable.Core;

namespace IIIF.Manifests.Serializer.Viewer;

internal static class LenientJson
{
    /// <summary>
    ///     Reads JSON that may turn out to be something else, e.g. an error page or an unrelated posted message, which
    ///     gives null.
    /// </summary>
    public static T? TryRead<T>(string json) where T : TrackableObject
    {
        return TryRead(json, x => TrackableObject.TryParse<T>(x, out var result) ? result : null);
    }

    /// <inheritdoc cref="TryRead{T}(string)" />
    public static T? TryRead<T>(string json, Func<string, T?> read) where T : class
    {
        try
        {
            return read(json);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The JSON library's exception types aren't referenced here: this package depends on nothing but the SDK.
            return null;
        }
    }
}
