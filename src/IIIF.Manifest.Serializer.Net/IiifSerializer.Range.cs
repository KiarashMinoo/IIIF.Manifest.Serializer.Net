using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Shared;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer;

public static partial class IiifSerializer
{
    private static JObject WriteV3Range(Structure structure)
    {
        var obj = new JObject
        {
            ["id"] = structure.Id,
            ["type"] = "Range"
        };

        // Unlike on a Manifest, the label is optional, and clients leave unlabeled Ranges out of the navigation.
        if (structure.Label.Count > 0) obj["label"] = BuildLabelLanguageMapToken(structure.Label);

        WriteV3Behavior(structure, obj);

        if (structure.ViewingDirection is not null) obj["viewingDirection"] = structure.ViewingDirection.Value;

        if (structure.StartCanvas is not null) obj["start"] = new JObject { ["id"] = structure.StartCanvas, ["type"] = "Canvas" };

        if (structure.AccompanyingCanvas is not null) obj["accompanyingCanvas"] = WriteV3Canvas(structure.AccompanyingCanvas);

        var items = structure.Items.Select(WriteV3RangeItem).ToList();
        if (items.Count > 0) obj["items"] = new JArray(items);

        WriteV3NodeExtras(structure, obj);

        return obj;
    }

    private static JObject WriteV3RangeItem(IBaseItem item)
    {
        return item switch
        {
            Structure nested => WriteV3Range(nested),
            _ => new JObject { ["id"] = item.Id, ["type"] = item is RangeReference ? "Range" : "Canvas" }
        };
    }

    private static Structure ReadV3Range(JObject obj)
    {
        var structure = new Structure(ReadRequiredString(obj, "id")).SetLabel(ReadLabels(obj["label"]));

        ReadV3Behavior(obj, structure);

        if ((string?)obj["viewingDirection"] is { } viewingDirection) structure.SetViewingDirection(new ViewingDirection(viewingDirection));

        if (obj["start"] is JObject startObj && ReadV3CanvasReferenceId(startObj) is { } startCanvasId) structure.SetStartCanvas(startCanvasId);

        if (obj["accompanyingCanvas"] is JObject accompanyingObj) structure.SetAccompanyingCanvas(ReadV3Canvas(accompanyingObj));

        foreach (var itemObj in obj["items"]?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
            switch ((string?)itemObj["type"])
            {
                case "Range" when itemObj["items"] is null && itemObj["label"] is null:
                    structure.AddRangeReference(ReadRequiredString(itemObj, "id"));
                    break;
                case "Range":
                    structure.AddItem(ReadV3Range(itemObj));
                    break;
                case "Canvas":
                case "SpecificResource":
                    if (ReadV3CanvasReferenceId(itemObj) is { } canvasId) structure.AddCanvasReference(canvasId);
                    break;
            }

        ReadV3NodeExtras(obj, structure);

        return structure;
    }

    /// <summary>
    ///     Reads a reference to a Canvas or a part of one. A SpecificResource with a FragmentSelector becomes the
    ///     equivalent fragment URI, the form 2.x uses; other selectors can't be stored, so only the Canvas is kept.
    /// </summary>
    private static string? ReadV3CanvasReferenceId(JObject obj)
    {
        if ((string?)obj["type"] != "SpecificResource") return (string?)obj["id"];

        var source = obj["source"];
        var id = source is JObject sourceObj ? (string?)sourceObj["id"] : (string?)source;
        var selector = obj["selector"] is JArray selectors ? selectors.OfType<JObject>().FirstOrDefault() : obj["selector"] as JObject;
        if (id is null || (string?)selector?["type"] != "FragmentSelector" || (string?)selector["value"] is not { Length: > 0 } fragment) return id;

        return $"{id}#{fragment}";
    }
}