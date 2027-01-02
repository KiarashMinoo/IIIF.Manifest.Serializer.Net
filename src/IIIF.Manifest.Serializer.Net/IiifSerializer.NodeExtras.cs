using System.Globalization;
using IIIF.Manifests.Serializer.Helpers;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Shared;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer;

/// <summary>
///     Every BaseNode-generic descriptive/linking property valid on Manifest, Collection, Canvas, and
///     Range alike: rights, requiredStatement, partOf, summary, metadata, thumbnail, rendering,
///     homepage, seeAlso, behavior, navDate. <see cref="Properties.Provider" /> is wired up separately by its own
///     callers (see <c>IiifSerializer.Provider.cs</c>), since per spec it's only valid on
///     Manifest/Collection. The individual resource types read/written here each have their own
///     partial file: <c>IiifSerializer.Metadata.cs</c>, <c>IiifSerializer.ImageLikeResources.cs</c>
///     (thumbnail/logo), <c>IiifSerializer.LinkResources.cs</c> (rendering/homepage/seeAlso).
/// </summary>
public static partial class IiifSerializer
{
    private static void WriteV3NodeExtras<TBaseNode>(BaseNode<TBaseNode> node, JObject obj) where TBaseNode : BaseNode<TBaseNode>
    {
        WriteV3NavDate(node, obj);

        if (node.Rights is not null) obj["rights"] = node.Rights.Value;

        if (node.RequiredStatement is not null)
            obj["requiredStatement"] = new JObject
            {
                ["label"] = BuildLabelLanguageMapToken(node.RequiredStatement.Label),
                ["value"] = BuildDescriptionLanguageMapToken(node.RequiredStatement.Value)
            };

        var partOf = node.PartOf.Select(WriteV3PartOf).ToList();
        if (partOf.Count > 0) obj["partOf"] = new JArray(partOf);

        if (node.Summary.Count > 0) obj["summary"] = BuildDescriptionLanguageMapToken(node.Summary);

        var metadata = node.Metadata.Select(WriteV3Metadata).ToList();
        if (metadata.Count > 0) obj["metadata"] = new JArray(metadata);

        var thumbnails = node.Thumbnails.Select(WriteV3Thumbnail).ToList();
        if (thumbnails.Count > 0) obj["thumbnail"] = new JArray(thumbnails);

        var rendering = node.Rendering.Select(WriteV3Rendering).ToList();
        if (rendering.Count > 0) obj["rendering"] = new JArray(rendering);

        var homepage = node.Homepage.Select(WriteV3Homepage).ToList();
        if (homepage.Count > 0) obj["homepage"] = new JArray(homepage);

        var seeAlso = node.SeeAlso.Select(WriteV3SeeAlso).ToList();
        if (seeAlso.Count > 0) obj["seeAlso"] = new JArray(seeAlso);

        // Embedded/inline services directly on this resource (BaseItem.Service) - distinct from
        // Manifest's top-level, 3.0-only centralized Services array (written separately in
        // WriteV3Manifest). Context-preserving (WriteV3Service, not WriteV3EmbeddedResourceService)
        // since an inline service on a real top-level resource legitimately declares its own
        // @context, unlike a service embedded on a content-resource body.
        var services = node.Service.Select(WriteV3Service).ToList();
        if (services.Count > 0) obj["service"] = new JArray(services);

        WriteV3AdditionalProperties(node, obj);
    }

    private static JObject WriteV3PartOf(PartOf partOf)
    {
        var obj = new JObject { ["id"] = partOf.Id, ["type"] = partOf.Type };
        WriteV3AdditionalProperties(partOf, obj);
        return obj;
    }

    private static PartOf ReadV3PartOf(JObject obj, string defaultType)
    {
        var partOf = new PartOf(ReadRequiredString(obj, "id"), (string?)obj["type"] ?? defaultType);
        ReadV3UnknownProperties(obj, partOf, "id", "type");
        return partOf;
    }

    /// <param name="obj">The JSON that <paramref name="node" /> is read from.</param>
    /// <param name="node">The node to complete.</param>
    /// <param name="known">The properties that the caller reads itself. All others that aren't known here are kept as they are.</param>
    private static void ReadV3NodeExtras<TBaseNode>(JObject obj, BaseNode<TBaseNode> node, params string[] known) where TBaseNode : BaseNode<TBaseNode>
    {
        ReadV3NavDate(obj, node);

        if ((string?)obj["rights"] is { } rights) node.SetRights(new Rights(rights));

        if (obj["requiredStatement"] is JObject requiredStatementObj)
        {
            var label = ReadLabels(requiredStatementObj["label"]);
            var value = ReadDescriptions(requiredStatementObj["value"]);
            node.SetRequiredStatement(new RequiredStatement(label, value));
        }

        foreach (var partOfObj in ReadObjects(obj["partOf"])) node.AddPartOf(ReadV3PartOf(partOfObj, "Manifest"));

        if (obj["summary"] is { } summaryToken) node.SetSummary(ReadDescriptions(summaryToken));

        foreach (var metadataObj in ReadObjects(obj["metadata"])) node.AddMetadata(ReadV3Metadata(metadataObj));

        foreach (var thumbnailObj in ReadObjects(obj["thumbnail"])) node.AddThumbnail(ReadV3Thumbnail(thumbnailObj));

        foreach (var renderingObj in ReadObjects(obj["rendering"])) node.AddRendering(ReadV3Rendering(renderingObj));

        foreach (var homepageObj in ReadObjects(obj["homepage"])) node.AddHomepage(ReadV3Homepage(homepageObj));

        foreach (var seeAlsoObj in ReadObjects(obj["seeAlso"])) node.AddSeeAlso(ReadV3SeeAlso(seeAlsoObj));

        foreach (var serviceObj in ReadObjects(obj["service"]))
            if (ReadV3Service(serviceObj) is { } service)
                node.AddService(service);

        // navPlace (extensions/IIIF.Manifest.Serializer.Net.NavPlace) - core can't reference the
        // extension assembly, so the JSON key name is necessarily hardcoded here.
        ReadV3AdditionalProperty(obj, node, "navPlace");

        ReadV3UnknownProperties(obj, node,
        [
            .. known, "id", "type", "label", "behavior", "navDate", "rights", "requiredStatement", "partOf", "summary", "metadata", "thumbnail", "rendering", "homepage",
            "seeAlso", "service"
        ]);
    }


    private static void WriteV3NavDate<TBaseNode>(BaseNode<TBaseNode> node, JObject obj) where TBaseNode : BaseNode<TBaseNode>
    {
        if (node.NavDate is not { } navDate) return;

        // The time zone is required, and UTC recommended. A date that doesn't say what it is was meant as UTC.
        var utc = navDate.Kind == DateTimeKind.Local ? navDate.ToUniversalTime() : navDate;
        obj["navDate"] = utc.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);
    }

    private static void ReadV3NavDate<TBaseNode>(JObject obj, BaseNode<TBaseNode> node) where TBaseNode : BaseNode<TBaseNode>
    {
        if (ReadV3Date(obj["navDate"]) is { } navDate) node.SetNavDate(navDate);
    }

    private static DateTime? ReadV3Date(JToken? token)
    {
        if (token?.Type != JTokenType.String) return null;

        const DateTimeStyles styles = DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal;
        var text = (string)token!;
        return DateTime.TryParseExact(text, DatetimeHelper.formats, CultureInfo.InvariantCulture, styles, out var date) ||
               DateTime.TryParse(text, CultureInfo.InvariantCulture, styles, out date) // e.g. with fractions of seconds
            ? date
            : null;
    }

    private static void WriteV3Behavior<TBaseNode>(BaseNode<TBaseNode> node, JObject obj) where TBaseNode : BaseNode<TBaseNode>
    {
        var behaviorValues = node.Behavior.Select(x => x.Value).ToList();
        if (behaviorValues.Count == 0) behaviorValues.AddRange(node.ViewingHints.Select(x => x.Value));

        if (behaviorValues.Count > 0) obj["behavior"] = new JArray(behaviorValues);
    }

    private static void ReadV3Behavior<TBaseNode>(JObject obj, BaseNode<TBaseNode> node) where TBaseNode : BaseNode<TBaseNode>
    {
        foreach (var behavior in ReadStringArray(obj["behavior"])) node.AddBehavior(new Behavior(behavior));
    }
}