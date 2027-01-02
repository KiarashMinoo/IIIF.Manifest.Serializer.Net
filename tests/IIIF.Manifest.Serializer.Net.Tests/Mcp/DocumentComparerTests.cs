using System.Collections.Generic;
using System.Linq;
using IIIF.Manifests.Serializer.Mcp;

namespace IIIF.Manifests.Serializer.Tests.Mcp;

public class DocumentComparerTests
{
    [Fact]
    public void Compare_InsertedResource_IsOneChange()
    {
        var change = Compare("""{"items":[{"id":"1"},{"id":"2"}]}""", """{"items":[{"id":"0"},{"id":"1"},{"id":"2"}]}""").Should().ContainSingle().Which;

        change.Should().Be(new Change("added", "$.items[0]", "0", null, """{"id":"0"}"""));
    }

    [Fact]
    public void Compare_ChangedValue_NamesTheClosestResource()
    {
        var change = Compare("""{"id":"m","items":[{"id":"1","label":{"en":["a"]}}]}""", """{"id":"m","items":[{"id":"1","label":{"en":["b"]}}]}""").Should().ContainSingle().Which;

        change.Should().Be(new Change("changed", "$.items[0].label.en[0]", "1", "\"a\"", "\"b\""));
    }

    [Fact]
    public void Compare_MovedResources_AreOneChange()
    {
        Compare("""{"id":"m","items":[{"id":"1"},{"id":"2"},{"id":"3"}]}""", """{"id":"m","items":[{"id":"3"},{"id":"1"},{"id":"2"}]}""")
            .Should().Equal(new Change("reordered", "$.items", "m", null, null));
    }

    [Fact]
    public void Compare_Metadata_IsMatchedByLabel()
    {
        Compare("""{"metadata":[{"label":"a","value":"1"},{"label":"b","value":"2"}]}""", """{"metadata":[{"label":"x","value":"0"},{"label":"a","value":"1"},{"label":"b","value":"3"}]}""")
            .Select(x => (x.Kind, x.Path)).Should().Equal(("changed", "$.metadata[1].value"), ("added", "$.metadata[0]"));
    }

    [Fact]
    public void Compare_DuplicateIds_AreMatchedOneByOne()
    {
        Compare("""[{"id":"1","n":1},{"id":"1","n":2}]""", """[{"id":"1","n":1},{"id":"1","n":3}]""").Select(x => x.Path).Should().Equal("$[1].n");
    }

    [Fact]
    public void Compare_IdsOfAnnotationPages_OnlyCountForReferences()
    {
        Compare("""[{"id":"1","type":"AnnotationPage","items":[{"id":"a"}]}]""", """[{"id":"2","type":"AnnotationPage","items":[{"id":"b"}]}]""")
            .Select(x => x.Path).Should().Equal("$[0].items[0]", "$[0].items[0]");
        Compare("""[{"id":"1","type":"AnnotationPage"}]""", """[{"id":"2","type":"AnnotationPage"}]""").Should().HaveCount(2);
    }

    [Fact]
    public void Compare_PropertiesAndTypes_AreCompared()
    {
        Compare("""{"a":1,"b":[1],"c":1}""", """{"c":1,"b":{},"d":2}""").Select(x => (x.Kind, x.Path))
            .Should().Equal(("removed", "$.a"), ("changed", "$.b"), ("added", "$.d"));
    }

    [Fact]
    public void Compare_LongValues_AreShortened()
    {
        Compare("{}", $$"""{"a":"{{new string('x', 5000)}}"}""").Single().After.Should().HaveLength(201).And.EndWith("…");
    }

    private static IReadOnlyList<Change> Compare(string first, string second)
    {
        return DocumentComparer.Compare(IiifDocument.ParseJson(first), IiifDocument.ParseJson(second));
    }
}
