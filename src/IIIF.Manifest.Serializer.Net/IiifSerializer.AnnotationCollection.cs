using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Properties;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer;

public static partial class IiifSerializer
{
    private static JObject WriteV3AnnotationCollection(AnnotationCollection annotationCollection)
    {
        var obj = new JObject
        {
            ["@context"] = "http://iiif.io/api/presentation/3/context.json",
            ["id"] = annotationCollection.Id,
            ["type"] = "AnnotationCollection"
        };

        WriteV3Label(obj, annotationCollection.Label);

        if (annotationCollection.Total is not null) obj["total"] = annotationCollection.Total.Value;

        WriteV3Link(obj, annotationCollection, "first", annotationCollection.First);
        WriteV3Link(obj, annotationCollection, "last", annotationCollection.Last);

        WriteV3Behavior(annotationCollection, obj);
        WriteV3NodeExtras(annotationCollection, obj);

        return obj;
    }

    private static AnnotationCollection ReadV3AnnotationCollection(JObject obj)
    {
        var annotationCollection = new AnnotationCollection(ReadRequiredString(obj, "id")).SetLabel(ReadLabels(obj["label"]));

        if ((int?)obj["total"] is { } total) annotationCollection.SetTotal(total);

        if (ReadV3Link(obj, annotationCollection, "first") is { } first) annotationCollection.SetFirst(first);

        if (ReadV3Link(obj, annotationCollection, "last") is { } last) annotationCollection.SetLast(last);

        ReadV3Behavior(obj, annotationCollection);
        ReadV3Context(obj, annotationCollection);
        ReadV3NodeExtras(obj, annotationCollection, "total", "first", "last");

        return annotationCollection;
    }
}