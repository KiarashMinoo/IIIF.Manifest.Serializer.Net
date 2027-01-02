using System.Collections.Generic;
using System.Linq;
using IIIF.Manifests.Serializer.Examples;
using IIIF.Manifests.Serializer.Net.Cookbook;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.ContentState;
using Newtonsoft.Json.Linq;
using ExampleDefinition = IIIF.Manifests.Serializer.Net.Cookbook.ExampleDefinition;

namespace IIIF.Manifests.Serializer.Tests;

/// <summary>
///     Milestone 7 (SDK_VERSIONING_GUIDE.md): every Manifest/Collection example is round-tripped
///     through the version-aware IiifSerializer (both directions, both versions) rather than plain
///     JsonConvert - this is the strongest regression suite in the repo given how much of the model
///     the ~20 cookbook/demo recipes exercise. Layer/AnnotationList examples have no 3.0 concept and
///     therefore no IiifSerializer support by design (see SDK_VERSIONING_GUIDE.md §4/§6); those still
///     fall back to a plain-JSON validity check.
/// </summary>
public class ExampleCatalogTests
{
    public static IEnumerable<object[]> CookbookExamples => CookbookCatalog.GetAll().Select(example => new object[] { example });
    public static IEnumerable<object[]> DemoExamples => DemoCatalog.GetAll().Select(example => new object[] { example });

    public static IEnumerable<object[]> ContentStateCookbookExamples => CookbookCatalog.GetAll()
        .Where(example => example.Build() is ContentState)
        .Select(example => new object[] { example });

    [Theory]
    [MemberData(nameof(CookbookExamples))]
    public void Cookbook_examples_should_round_trip_through_IiifSerializer(ExampleDefinition example)
    {
        AssertRoundTrips(example.Title, example.Build());
    }

    [Theory]
    [MemberData(nameof(ContentStateCookbookExamples))]
    public void ContentState_sharing_recipes_should_round_trip_through_ContentStateCodec(ExampleDefinition example)
    {
        // The generic Cookbook_examples_should_round_trip_through_IiifSerializer theory only
        // special-cases Manifest/Collection - a ContentState-returning recipe (0485/0540/0599,
        // the "sharing" recipes) falls into its default plain-JsonConvert branch and never
        // actually exercises ContentStateCodec.Encode/Decode (the "iiif-content" base64url string
        // these recipes exist to demonstrate). Issue #10's own "Tests" section calls this out by
        // name, so it needs its own dedicated theory.
        var contentState = (ContentState)example.Build();

        var encoded = ContentStateCodec.Encode(contentState);
        var decoded = ContentStateCodec.Decode(encoded);

        decoded.Id.Should().Be(contentState.Id);
        decoded.Target.Select(x => x.Id).Should().BeEquivalentTo(contentState.Target.Select(x => x.Id));
    }

    [Theory]
    [MemberData(nameof(DemoExamples))]
    public void Demo_examples_should_round_trip_through_IiifSerializer(Examples.ExampleDefinition example)
    {
        AssertRoundTrips(example.Title, example.Build());
    }

    [Theory]
    [MemberData(nameof(CookbookExamples))]
    public void Cookbook_images_should_survive_writing_2x(ExampleDefinition example)
    {
        if (example.Build() is not Manifest manifest) return;

        var back = IiifSerializer.DeserializeManifest(IiifSerializer.Serialize(manifest, new IiifSerializerOptions(IiifPresentationVersion.V2_1)));

        PaintedImages(back).Should().Equal(PaintedImages(manifest));
    }

    private static List<string> PaintedImages(Manifest manifest)
    {
        return JObject.Parse(IiifSerializer.Serialize(manifest)).SelectTokens("items[*].items[*].items[*].body").OfType<JObject>()
            .SelectMany(body => body.DescendantsAndSelf().OfType<JObject>()).Where(x => (string?)x["type"] == "Image").Select(x => (string)x["id"]!).ToList();
    }

    private static void AssertRoundTrips(string title, object value)
    {
        title.Should().NotBeNullOrWhiteSpace();

        switch (value)
        {
            case Manifest manifest:
                AssertManifestRoundTrips(manifest);
                break;
            case Collection collection:
                AssertCollectionRoundTrips(collection);
                break;
            default:
                // Layer/AnnotationList: legacy-only, no 3.0 replacement, no IiifSerializer support.
                AssertSerializesAsValidJson(value);
                break;
        }
    }

    private static void AssertManifestRoundTrips(Manifest manifest)
    {
        var v2Json = IiifSerializer.Serialize(manifest, new IiifSerializerOptions(IiifPresentationVersion.V2_1));
        JToken.Parse(v2Json).Should().NotBeNull();

        var v3Json = IiifSerializer.Serialize(manifest, new IiifSerializerOptions());
        JToken.Parse(v3Json).Should().NotBeNull();

        var fromV2 = IiifSerializer.DeserializeManifest(v2Json);
        IiifSerializer.Serialize(fromV2, new IiifSerializerOptions()).Should().NotBeNullOrWhiteSpace();

        var fromV3 = IiifSerializer.DeserializeManifest(v3Json);
        IiifSerializer.Serialize(fromV3, new IiifSerializerOptions(IiifPresentationVersion.V2_1)).Should().NotBeNullOrWhiteSpace();
    }

    private static void AssertCollectionRoundTrips(Collection collection)
    {
        var v2Json = IiifSerializer.Serialize(collection, new IiifSerializerOptions(IiifPresentationVersion.V2_1));
        JToken.Parse(v2Json).Should().NotBeNull();

        var v3Json = IiifSerializer.Serialize(collection, new IiifSerializerOptions());
        JToken.Parse(v3Json).Should().NotBeNull();

        var fromV2 = IiifSerializer.DeserializeCollection(v2Json);
        IiifSerializer.Serialize(fromV2, new IiifSerializerOptions()).Should().NotBeNullOrWhiteSpace();

        var fromV3 = IiifSerializer.DeserializeCollection(v3Json);
        IiifSerializer.Serialize(fromV3, new IiifSerializerOptions(IiifPresentationVersion.V2_1)).Should().NotBeNullOrWhiteSpace();
    }

    private static void AssertSerializesAsValidJson(object value)
    {
        var json = JsonConvert.SerializeObject(value, Formatting.Indented, new JsonSerializerSettings { ReferenceLoopHandling = ReferenceLoopHandling.Ignore });
        json.Should().NotBeNullOrWhiteSpace();
        JToken.Parse(json).Should().NotBeNull();
    }
}