using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Mcp;

/// <param name="Kind">added, removed, changed, or reordered.</param>
/// <param name="Path">Where it is in the 3.0 form of the first document, or of the second one for what was added.</param>
/// <param name="Resource">The id of the closest resource that has one.</param>
/// <param name="Before">The start of the JSON in the first document.</param>
/// <param name="After">The start of the JSON in the second document.</param>
internal sealed record Change(string Kind, string Path, string? Resource, string? Before, string? After);

/// <summary>
///     Lists the differences between two documents of the same version. Resources in lists are matched by id and metadata by label, so
///     one inserted page isn't reported as a change of all pages after it. The ids of annotation pages aren't compared: 2.x has none for
///     images, so the SDK makes them up, and every image of a book would look replaced.
/// </summary>
internal sealed class DocumentComparer
{
    private const int MaxText = 200;

    private readonly List<Change> _changes = [];

    private DocumentComparer()
    {
    }

    public static IReadOnlyList<Change> Compare(JToken first, JToken second)
    {
        var comparer = new DocumentComparer();
        comparer.Compare(first, second, "$", null);
        return comparer._changes;
    }

    private void Compare(JToken first, JToken second, string path, string? resource)
    {
        switch (first, second)
        {
            case (JObject a, JObject b):
                CompareObjects(a, b, path, Id(a) ?? resource);
                break;
            case (JArray a, JArray b):
                CompareLists(a, b, path, resource);
                break;
            default:
                if (!JToken.DeepEquals(first, second)) Add("changed", path, resource, first, second);
                break;
        }
    }

    private void CompareObjects(JObject first, JObject second, string path, string? resource)
    {
        foreach (var property in first.Properties())
        {
            if (property.Name == "id" && IsEmbeddedPage(first) && IsEmbeddedPage(second)) continue;

            var propertyPath = $"{path}.{property.Name}";
            if (second.Property(property.Name) is { } other) Compare(property.Value, other.Value, propertyPath, resource);
            else Add("removed", propertyPath, resource, property.Value, null);
        }

        foreach (var property in second.Properties())
            if (first.Property(property.Name) is null)
                Add("added", $"{path}.{property.Name}", resource, null, property.Value);
    }

    private void CompareLists(JArray first, JArray second, string path, string? resource)
    {
        var matches = new int[first.Count];
        Array.Fill(matches, -1);
        var taken = new bool[second.Count];

        Match(first, second, matches, taken, x => x, JToken.EqualityComparer);
        Match(first, second, matches, taken, Key, EqualityComparer<string>.Default);

        Match(first, second, matches, taken, x => IsEmbeddedPage(x) ? "page" : null, EqualityComparer<string>.Default);

        // What is left has no key, or one that the other list doesn't have. Without a key, the order is all there is to go by.
        var next = 0;
        for (var i = 0; i < first.Count; i++)
        {
            if (matches[i] >= 0 || !IsMatchedByOrder(first[i])) continue;

            while (next < second.Count && (taken[next] || !IsMatchedByOrder(second[next]))) next++;
            if (next == second.Count) break;

            matches[i] = next;
            taken[next] = true;
        }

        var last = -1;
        var reordered = false;
        for (var i = 0; i < first.Count; i++)
        {
            var itemPath = $"{path}[{i}]";
            if (matches[i] < 0)
            {
                Add("removed", itemPath, Id(first[i]) ?? resource, first[i], null);
                continue;
            }

            reordered |= matches[i] < last;
            last = matches[i];
            Compare(first[i], second[matches[i]], itemPath, resource);
        }

        for (var i = 0; i < second.Count; i++)
            if (!taken[i])
                Add("added", $"{path}[{i}]", Id(second[i]) ?? resource, null, second[i]);

        if (reordered) _changes.Add(new Change("reordered", Text.Shorten(path, MaxText), Shorten(resource), null, null));
    }

    private static void Match<TKey>(JArray first, JArray second, int[] matches, bool[] taken, Func<JToken, TKey?> key, IEqualityComparer<TKey> comparer)
        where TKey : class
    {
        var candidates = new Dictionary<TKey, Queue<int>>(comparer);
        for (var i = 0; i < second.Count; i++)
        {
            if (taken[i] || key(second[i]) is not { } value) continue;

            if (!candidates.TryGetValue(value, out var indices)) candidates.Add(value, indices = new Queue<int>());
            indices.Enqueue(i);
        }

        for (var i = 0; i < first.Count; i++)
        {
            if (matches[i] >= 0 || key(first[i]) is not { } value || !candidates.TryGetValue(value, out var indices) || indices.Count == 0) continue;

            matches[i] = indices.Dequeue();
            taken[matches[i]] = true;
        }
    }

    private static string? Key(JToken token)
    {
        if (Id(token) is { } id) return "id " + id;

        return token is JObject obj && obj["label"] is { } label && obj["value"] is not null ? "label " + label.ToString(Formatting.None) : null;
    }

    // Without items, it is a reference, and the id is all that it has.
    private static bool IsEmbeddedPage(JToken token)
    {
        return token is JObject obj && obj["type"] is JValue { Value: "AnnotationPage" } && obj["items"] is not null;
    }

    private static bool IsMatchedByOrder(JToken token)
    {
        return Key(token) is null;
    }

    private static string? Id(JToken token)
    {
        return (token as JObject)?["id"] is JValue { Value: string id } ? id : null;
    }

    private void Add(string kind, string path, string? resource, JToken? before, JToken? after)
    {
        _changes.Add(new Change(kind, Text.Shorten(path, MaxText), Shorten(resource), Shorten(before?.ToString(Formatting.None)), Shorten(after?.ToString(Formatting.None))));
    }

    private static string? Shorten(string? text)
    {
        return text is null ? null : Text.Shorten(text, MaxText);
    }
}
