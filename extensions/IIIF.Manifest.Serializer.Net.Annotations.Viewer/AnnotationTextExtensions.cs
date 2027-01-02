using System.Net;
using System.Text.RegularExpressions;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Choice;
using IIIF.Manifests.Serializer.Nodes.Contents.Textual.Resource;
using IIIF.Manifests.Serializer.Shared.Content.Resources;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>
///     What an annotation says.
/// </summary>
public static class AnnotationTextExtensions
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    /// <summary>
    ///     Returns the texts of the annotation as plain text, one per line, e.g. for a text block beside the viewer. Of a
    ///     <see cref="Choice" />, the first item counts, which is the default one. Markup in HTML texts is removed.
    /// </summary>
    /// <returns>Empty if the annotation has no text of its own, such as a link.</returns>
    public static string GetText(this Annotation annotation)
    {
        if (annotation is null) throw new ArgumentNullException(nameof(annotation));

        return string.Join("\n", annotation.Bodies.Select(FindText).OfType<TextualBody>().Select(ToPlainText).Where(x => x.Length > 0));
    }

    private static TextualBody? FindText(IBaseResource? body)
    {
        return body switch
        {
            TextualBody text => text,
            SpecificResource resource => FindText(resource.Source),
            Choice choice => FindText(choice.Items.FirstOrDefault()),
            _ => null
        };
    }

    private static string ToPlainText(TextualBody body)
    {
        if (body.Format != "text/html") return body.Value.Trim();

        var text = Regex.Replace(body.Value, @"<br\s*/?>|</(p|div|li|h[1-6])>", "\n", RegexOptions.IgnoreCase, Timeout);
        return WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]*>", string.Empty, RegexOptions.None, Timeout)).Trim();
    }
}
