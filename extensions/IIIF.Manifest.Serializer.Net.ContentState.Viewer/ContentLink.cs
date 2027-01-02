using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.ContentState;
using IIIF.Manifests.Serializer.Viewer;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     A link to a page of a manifest, or a part of the page, that every viewer with support for IIIF Content State 1.0 can
///     open.
/// </summary>
public sealed class ContentLink
{
    private const string Parameter = "iiif-content";
    private const string RegionParameter = "xywh=";

    private ContentLink(ContentStateTarget target, string manifestId)
    {
        Target = target;
        ManifestId = manifestId;
    }

    /// <summary>
    ///     Address of the manifest to load. If the link is only an address, it is that address, which can also lead to another
    ///     kind of document. Always <c>http</c> or <c>https</c>, but otherwise as trustworthy as the link itself.
    /// </summary>
    public string ManifestId { get; }

    /// <summary>What the link leads to.</summary>
    public ContentStateTarget Target { get; }

    /// <summary>Creates a link.</summary>
    /// <param name="manifest">The manifest that is shown. Its id has to be the address it can be loaded from.</param>
    /// <param name="target">The canvas, and optionally a part of it, e.g. <see cref="RegionSelection.Selected" />.</param>
    public static ContentLink Create(Manifest manifest, CanvasTarget target)
    {
        if (manifest is null) throw new ArgumentNullException(nameof(manifest));
        if (target is null) throw new ArgumentNullException(nameof(target));

        var id = target.Region is { } region
            ? FormattableString.Invariant($"{target.CanvasId}#{RegionParameter}{region.X:0.###},{region.Y:0.###},{region.Width:0.###},{region.Height:0.###}")
            : target.CanvasId;
        return new ContentLink(new ContentStateTarget(id, "Canvas").SetPartOf(manifest.Id), manifest.Id);
    }

    /// <summary>
    ///     Reads what a user has pasted or an application was started with: the address of a viewer with an
    ///     <c>iiif-content</c> parameter, the value of that parameter, the JSON of a content state, or the address of a manifest.
    /// </summary>
    /// <returns>False if it is none of these, or doesn't say which manifest to load.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out ContentLink? link)
    {
        link = null;
        text = text?.Trim();
        if (string.IsNullOrEmpty(text)) return false;

        var content = IsWebAddress(text) ? FindParameter(text) ?? text : text;
        try
        {
            var target = ReadTarget(content);
            if (target is null) return false;

            var address = SplitFragment(target.Id).Address;
            var manifestId = target.ResourceType switch
            {
                null => target.PartOfId ?? address,
                "Manifest" => address, // it can be part of a collection
                _ => target.PartOfId
            };
            if (!IsWebAddress(manifestId)) return false;

            link = new ContentLink(target, manifestId);
            return true;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentException) // the last one if e.g. an id isn't a text
        {
            return false;
        }
    }

    /// <summary>
    ///     Finds the place in the manifest that the link leads to. Pass it to the viewer's <c>GoTo</c>, and to
    ///     <see cref="RegionSelection.Selected" /> to mark it.
    /// </summary>
    /// <param name="manifest">The manifest loaded from <see cref="ManifestId" />.</param>
    /// <returns>Null if the link leads to the manifest as a whole, or to something that isn't a canvas of it.</returns>
    public CanvasTarget? FindTarget(Manifest manifest)
    {
        if (manifest is null) throw new ArgumentNullException(nameof(manifest));

        // Some canvas ids contain a fragment themselves.
        var canvas = manifest.Items.OfType<Canvas>()
            .Where(x => Target.Id == x.Id || Target.Id.StartsWith(x.Id + "#", StringComparison.Ordinal))
            .OrderByDescending(x => x.Id.Length).FirstOrDefault();
        return canvas is null ? null : new CanvasTarget(canvas.Id, ParseRegion(Target.Id[canvas.Id.Length..].TrimStart('#'), canvas));
    }

    /// <summary>Returns the content state string, which is the value of the <c>iiif-content</c> parameter.</summary>
    public string Encode()
    {
        return ContentStateCodec.Encode(Target);
    }

    /// <summary>Returns the address that opens the link in a viewer.</summary>
    /// <param name="viewerUrl">
    ///     Address of a viewer that supports Content State, or one that is registered for your application.
    /// </param>
    public string ToUrl(string viewerUrl)
    {
        if (string.IsNullOrWhiteSpace(viewerUrl)) throw new ArgumentException("The address of the viewer is missing.", nameof(viewerUrl));

        var (address, fragment) = SplitFragment(viewerUrl);
        var separator = !address.Contains('?') ? "?" : address.EndsWith("?", StringComparison.Ordinal) || address.EndsWith("&", StringComparison.Ordinal) ? "" : "&";
        return $"{address}{separator}{Parameter}={Encode()}{(fragment.Length > 0 ? "#" + fragment : "")}";
    }

    private static ContentStateTarget? ReadTarget(string content)
    {
        if (IsWebAddress(content)) return new ContentStateTarget(content);

        // Only addresses carry an encoded content state. Elsewhere, such as on the clipboard, it is plain JSON.
        if (!content.StartsWith("{", StringComparison.Ordinal)) return ContentStateCodec.Decode(content).Target.FirstOrDefault();

        var json = JObject.Parse(content);
        return json.TryGetValue(ContentState.TargetJName, out var target)
            ? (target is JArray targets ? targets.FirstOrDefault() : target)?.ToObject<ContentStateTarget>()
            : json.ToObject<ContentStateTarget>();
    }

    private static string? FindParameter(string url)
    {
        var (address, _) = SplitFragment(url);
        var query = address.IndexOf('?');
        if (query < 0) return null;

        var value = address[(query + 1)..].Split('&').FirstOrDefault(x => x.StartsWith(Parameter + "=", StringComparison.Ordinal));
        return value is null ? null : Uri.UnescapeDataString(value[(Parameter.Length + 1)..]);
    }

    // The same rules as in Viewer.Core, whose own method is internal.
    private static ContentRegion? ParseRegion(string fragment, Canvas canvas)
    {
        var value = fragment.Split('&').FirstOrDefault(x => x.StartsWith(RegionParameter, StringComparison.Ordinal))?[RegionParameter.Length..];
        if (value is null) return null;

        var isPercent = value.StartsWith("percent:", StringComparison.Ordinal);
        var numbers = value[(value.IndexOf(':') + 1)..].Split(',')
            .Select(x => double.TryParse(x, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? number : double.NaN).ToList();
        if (numbers.Count != 4 || numbers.Any(x => double.IsNaN(x) || double.IsInfinity(x)) || numbers[2] <= 0 || numbers[3] <= 0) return null;
        if (!isPercent) return new ContentRegion(numbers[0], numbers[1], numbers[2], numbers[3]);
        if (canvas.Width is not > 0 || canvas.Height is not > 0) return null;

        var (x, y) = (canvas.Width.Value / 100d, canvas.Height.Value / 100d);
        return new ContentRegion(numbers[0] * x, numbers[1] * y, numbers[2] * x, numbers[3] * y);
    }

    private static (string Address, string Fragment) SplitFragment(string? url)
    {
        var index = url?.IndexOf('#') ?? -1;
        return index < 0 ? (url ?? string.Empty, string.Empty) : (url![..index], url[(index + 1)..]);
    }

    // Links come from anyone, so they must not make an application open files.
    private static bool IsWebAddress([NotNullWhen(true)] string? text)
    {
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
