using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrackableObject = IIIF.Manifests.Serializer.Shared.Trackable.Core.TrackableObject;

namespace IIIF.Manifests.Serializer.Nodes.Contents.ContentState;

/// <summary>
///     Encodes/decodes a <see cref="ContentState" /> to and from the "content state string" IIIF Content State API 1.0 uses
///     for the <c>iiif-content</c> query parameter (§6): the minified JSON, percent-encoded like JavaScript's
///     <c>encodeURIComponent</c>, and then as unpadded base64url.
/// </summary>
public static class ContentStateCodec
{
    public static string Encode(ContentState contentState)
    {
        if (contentState is null) throw new ArgumentNullException(nameof(contentState));

        return EncodeJson(contentState);
    }

    /// <summary>
    ///     Encodes only the target, which the specification recommends for links because it is shorter (§3.1). The
    ///     annotation around it is implied.
    /// </summary>
    public static string Encode(ContentStateTarget target)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));

        return EncodeJson(target);
    }

    /// <summary>
    ///     Reads a content state string: a whole annotation, or only its target. Strings without the percent-encoding, which
    ///     versions up to 3.0.20 of this SDK wrote, can be read too.
    /// </summary>
    /// <exception cref="FormatException">The string isn't base64url.</exception>
    /// <exception cref="JsonException">It doesn't contain a content state.</exception>
    public static ContentState Decode(string encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded)) throw new ArgumentException("Content state string cannot be null or whitespace.", nameof(encoded));

        var base64 = encoded.Replace('-', '+').Replace('_', '/');
        var padding = base64.Length % 4;
        if (padding is 2 or 3)
            base64 = base64.PadRight(base64.Length + (4 - padding), '=');
        else if (padding == 1) throw new FormatException("Invalid content state string: incorrect length.");

        var json = Encoding.UTF8.GetString(Convert.FromBase64String(base64));
        // Percent-encoded JSON starts with an encoded brace. In plain JSON, percent signs belong to the addresses.
        if (json.StartsWith("%", StringComparison.Ordinal)) json = Uri.UnescapeDataString(json);

        var serializer = JsonSerializer.Create(TrackableObject.JsonSerializerSettings);
        if (JToken.Parse(json) is not JObject content) throw new JsonSerializationException("Could not decode IIIF content state.");

        return content.ContainsKey(ContentState.TargetJName)
            ? content.ToObject<ContentState>(serializer)!
            : new ContentState(content.ToObject<ContentStateTarget>(serializer)!);
    }

    private static string EncodeJson(object value)
    {
        var json = JsonConvert.SerializeObject(value, Formatting.None, TrackableObject.JsonSerializerSettings);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(Uri.EscapeDataString(json)))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
