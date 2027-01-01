using System.Text.Json;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     Passes strings to and from scripts. Doesn't use <see cref="JsonSerializer" />, which is off in trimmed applications.
/// </summary>
internal static class JavaScript
{
    /// <summary>Returns a string literal.</summary>
    public static string Quote(string value)
    {
        return $"\"{JsonEncodedText.Encode(value)}\"";
    }

    /// <summary>Reads an array of strings; empty if it is something else, e.g. because the page isn't there anymore.</summary>
    public static IReadOnlyList<string> ReadStrings(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Array ? [.. document.RootElement.EnumerateArray().Select(x => x.GetString() ?? string.Empty)] : [];
    }
}
