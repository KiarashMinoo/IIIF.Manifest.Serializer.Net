using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer;
using Label = IIIF.Manifests.Serializer.Properties.Label;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     What to write below a quoted image, from the manifest. Missing details are empty. <see cref="ToString" /> puts them on
///     one line; for another style, use the properties.
/// </summary>
/// <param name="Title">Title of the object.</param>
/// <param name="Page">Label of the page, e.g. "12r".</param>
/// <param name="Attribution">The text that the owner requires to be shown, or else who provides the object.</param>
/// <param name="Rights">Address of the license or rights statement.</param>
/// <param name="Link">Address of the page or the part of it.</param>
public sealed record Citation(string Title, string Page, string Attribution, string Rights, string Link)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    /// <summary>Collects the details. The canvas's own attribution and rights take precedence over those of the manifest.</summary>
    /// <param name="manifest">The manifest that is shown.</param>
    /// <param name="target">The canvas, e.g. from <see cref="RegionSelection.Selected" />.</param>
    /// <param name="link">E.g. the result of <see cref="ContentLink.ToUrl" />.</param>
    /// <param name="culture">Which language to prefer; by default that of the user interface.</param>
    /// <exception cref="ArgumentException">The canvas isn't part of the manifest.</exception>
    public static Citation Create(Manifest manifest, CanvasTarget target, string link, CultureInfo? culture = null)
    {
        if (manifest is null) throw new ArgumentNullException(nameof(manifest));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (link is null) throw new ArgumentNullException(nameof(link));

        culture ??= CultureInfo.CurrentUICulture;
        var canvas = manifest.Items.OfType<Canvas>().FirstOrDefault(x => x.Id == target.CanvasId)
                     ?? throw new ArgumentException($"The manifest has no canvas '{target.CanvasId}'.", nameof(target));
        var attribution = Pick((canvas.RequiredStatement ?? manifest.RequiredStatement)?.Value.Select(x => (x.Value, x.Language)), culture);
        if (attribution.Length == 0) attribution = PickLabel(manifest.Provider.FirstOrDefault()?.Label, culture);

        return new Citation(PickLabel(manifest.Label, culture), PickLabel(canvas.Label, culture), attribution, (canvas.Rights ?? manifest.Rights)?.Value ?? string.Empty, link);
    }

    /// <summary>Returns e.g. <c>Title, Page. Attribution. Rights. Link</c>.</summary>
    public override string ToString()
    {
        var name = string.Join(", ", new[] { Title, Page }.Where(x => x.Length > 0));
        return string.Join(" ", new[] { name, Attribution, Rights }.Where(x => x.Length > 0).Select(x => ".!?؟".Contains(x[^1]) ? x : x + ".").Append(Link)).Trim();
    }

    private static string PickLabel(IReadOnlyCollection<Label>? labels, CultureInfo culture)
    {
        return Pick(labels?.Select(x => (x.Value, x.Language)), culture);
    }

    /// <summary>Picks the preferred language, or else texts without a language, English ones, or the first ones.</summary>
    private static string Pick(IEnumerable<(string Value, string? Language)>? texts, CultureInfo culture)
    {
        var byLanguage = (texts ?? []).GroupBy(x => x.Language is null or "none" or "@none" ? string.Empty : x.Language.Split('-')[0], x => x.Value, StringComparer.OrdinalIgnoreCase).ToList();
        var best = new[] { culture.TwoLetterISOLanguageName, string.Empty, "en" }
            .Select(language => byLanguage.FirstOrDefault(x => x.Key.Equals(language, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault(x => x is not null) ?? byLanguage.FirstOrDefault();
        return best is null ? string.Empty : string.Join(", ", best.Select(ToPlainText).Where(x => x.Length > 0));
    }

    // Required statements can contain HTML.
    private static string ToPlainText(string html)
    {
        var text = Regex.Replace(html, "</?[a-z][^>]*>", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout);
        return Regex.Replace(WebUtility.HtmlDecode(text), @"\s+", " ", RegexOptions.None, Timeout).Trim();
    }
}
