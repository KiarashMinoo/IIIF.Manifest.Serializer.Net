using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Label = IIIF.Manifests.Serializer.Properties.Label;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Turns the texts of a server into one plain text for the user.
/// </summary>
internal static partial class LabelText
{
    /// <summary>Picks the user's language, or else the best alternative. Returns an empty text if there is none.</summary>
    public static string Get(IReadOnlyCollection<Label> labels, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentUICulture;
        var byLanguage = labels.GroupBy(x => x.Language is null or "none" or "@none" ? string.Empty : x.Language, StringComparer.OrdinalIgnoreCase).ToList();
        var best = byLanguage.FirstOrDefault(x => x.Key.Equals(culture.Name, StringComparison.OrdinalIgnoreCase))
                   ?? byLanguage.FirstOrDefault(x => IsLanguage(x.Key, culture.TwoLetterISOLanguageName))
                   ?? byLanguage.FirstOrDefault(x => x.Key.Length == 0)
                   ?? byLanguage.FirstOrDefault(x => IsLanguage(x.Key, "en"))
                   ?? byLanguage.FirstOrDefault();
        return best is null ? string.Empty : string.Join(Environment.NewLine, best.Select(x => ToPlainText(x.Value)));
    }

    // Auth 1.0 texts can contain HTML. Links are kept as addresses, since they often lead to the terms of use.
    private static string ToPlainText(string? html)
    {
        var text = Link().Replace(html ?? string.Empty, "$2 ($1)");
        text = LineEnd().Replace(text, Environment.NewLine);
        return WebUtility.HtmlDecode(Tag().Replace(text, string.Empty)).Trim();
    }

    private static bool IsLanguage(string tag, string language)
    {
        return tag.Split('-')[0].Equals(language, StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex("""<a\s[^>]*href\s*=\s*["'](https?:[^"']+)["'][^>]*>([^<]*)</a>""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Link();

    [GeneratedRegex(@"<br\s*/?>|</(p|div|li)>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LineEnd();

    [GeneratedRegex("</?[a-z][^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Tag();
}
