using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Shared;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer;

public static partial class IiifSerializer
{
    private static JObject WriteV3Collection(Collection collection)
    {
        var obj = new JObject
        {
            ["@context"] = "http://iiif.io/api/presentation/3/context.json",
            ["id"] = collection.Id,
            ["type"] = "Collection"
        };

        WriteV3Label(obj, collection.Label);

        WriteV3Behavior(collection, obj);

        if (collection.ViewingDirection is not null) obj["viewingDirection"] = collection.ViewingDirection.Value;

        if (collection.AccompanyingCanvas is not null) obj["accompanyingCanvas"] = WriteV3Canvas(collection.AccompanyingCanvas);

        var items = collection.Items.Select(WriteV3CollectionItem).ToList();
        if (items.Count > 0) obj["items"] = new JArray(items);

        WriteV3NodeExtras(collection, obj);
        WriteV3Provider(collection, obj);

        return obj;
    }

    private static JObject WriteV3CollectionItem(IBaseItem item)
    {
        switch (item)
        {
            case Manifest { IsEmbedded: true } embedded:
                return WithoutContext(WriteV3Manifest(embedded));
            case Collection { IsEmbedded: true } embedded:
                return WithoutContext(WriteV3Collection(embedded));
        }

        var itemObj = new JObject
        {
            ["id"] = item.Id,
            ["type"] = item switch
            {
                Collection => "Collection",
                Manifest => "Manifest",
                _ => item.Type
            }
        };

        var label = item switch
        {
            Collection nested => nested.Label,
            Manifest manifest => manifest.Label,
            _ => []
        };

        if (label.Count > 0) itemObj["label"] = BuildLabelLanguageMapToken(label);

        // So that clients can build a calendar or timeline without loading every item.
        if (item is Collection collectionItem) WriteV3NavDate(collectionItem, itemObj);
        if (item is Manifest manifestItem) WriteV3NavDate(manifestItem, itemObj);

        return itemObj;
    }

    private static JObject WithoutContext(JObject obj)
    {
        obj.Remove(BaseItemContextName);
        return obj;
    }

    private static Collection ReadV3Collection(JObject obj)
    {
        var collection = new Collection(ReadRequiredString(obj, "id"), ReadLabels(obj["label"]));

        ReadV3Behavior(obj, collection);

        if ((string?)obj["viewingDirection"] is { } viewingDirection) collection.SetViewingDirection(new ViewingDirection(viewingDirection));

        if (obj["accompanyingCanvas"] is JObject accompanyingObj) collection.SetAccompanyingCanvas(ReadV3Canvas(accompanyingObj));

        foreach (var itemObj in ReadObjects(obj["items"]))
            switch ((string?)itemObj["type"])
            {
                case "Collection":
                    var nested = ReadV3Collection(itemObj);
                    nested.IsEmbedded = true;
                    collection.AddItem(nested);
                    break;
                case "Manifest":
                    var manifest = ReadV3Manifest(itemObj);
                    manifest.IsEmbedded = true;
                    collection.AddItem(manifest);
                    break;
            }

        ReadV3Context(obj, collection);
        ReadV3NodeExtras(obj, collection, "viewingDirection", "accompanyingCanvas", "items", "provider");
        ReadV3Provider(obj, collection);

        return collection;
    }
}