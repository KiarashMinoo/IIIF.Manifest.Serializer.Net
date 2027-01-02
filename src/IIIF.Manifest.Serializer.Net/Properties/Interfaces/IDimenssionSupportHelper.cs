using IIIF.Manifests.Serializer.Helpers;
using IIIF.Manifests.Serializer.Shared;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Properties.Interfaces;

public static class IDimenssionSupportHelper
{
    public static T SetHeight<T>(this T item, JToken element) where T : BaseItem<T>, IDimensionSupport<T>
    {
        var jHeight = element.TryGetToken(Constants.HeightJName);
        if (jHeight != null)
            item.SetDimension(nameof(item.Height), jHeight.Value<int>());

        return item;
    }

    public static T SetWidth<T>(this T item, JToken element) where T : BaseItem<T>, IDimensionSupport<T>
    {
        var jWidth = element.TryGetToken(Constants.WidthJName);
        if (jWidth != null)
            item.SetDimension(nameof(item.Width), jWidth.Value<int>());

        return item;
    }
}