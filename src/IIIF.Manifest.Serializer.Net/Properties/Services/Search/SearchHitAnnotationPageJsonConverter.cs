using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Properties.Services.Search;

/// <summary>
///     Content Search 2.0 defines <c>annotations</c> as an array that contains a single AnnotationPage.
///     <see cref="SearchResponse.Annotations" /> exposes that page directly, and this converter adds and
///     removes the array. Reading also accepts a bare page, which earlier versions of this library wrote.
/// </summary>
internal sealed class SearchHitAnnotationPageJsonConverter : JsonConverter<SearchHitAnnotationPage>
{
    public override SearchHitAnnotationPage? ReadJson(JsonReader reader, Type objectType,
        SearchHitAnnotationPage? existingValue, bool hasExistingValue, JsonSerializer serializer)
    {
        var token = JToken.Load(reader);

        if (token is not JArray array) return token.ToObject<SearchHitAnnotationPage>(serializer);

        var pages = array.Select(x => x.ToObject<SearchHitAnnotationPage>(serializer)!).ToList();

        // More than one page is not expected, but its entries should not get lost.
        return pages.Count switch
        {
            0 => null,
            1 => pages[0],
            _ => new SearchHitAnnotationPage(pages.SelectMany(x => x.Items).ToList())
        };
    }

    public override void WriteJson(JsonWriter writer, SearchHitAnnotationPage? value, JsonSerializer serializer)
    {
        if (value is null)
        {
            writer.WriteNull();
            return;
        }

        writer.WriteStartArray();
        serializer.Serialize(writer, value);
        writer.WriteEndArray();
    }
}
