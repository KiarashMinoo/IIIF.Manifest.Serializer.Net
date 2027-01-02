using System;
using System.Linq;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties.Services;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

public class PhysicalDimensionsTests
{
    private const string OtherService = """{ "id": "https://example.org/search", "type": "SearchService2", "profile": "http://iiif.io/api/search/2/search" }""";

    [Fact]
    public void PhysicalSize_WithTheExampleOfTheSpecification_MultipliesTheCanvasSize()
    {
        var canvas = CreateCanvas().SetPhysicalDimensions(0.0025, PhysicalUnit.Inch);

        canvas.PhysicalSize!.Value.Width.Should().BeApproximately(10, 1e-9);
        canvas.PhysicalSize!.Value.Height.Should().BeApproximately(15, 1e-9);
        canvas.PhysicalSize!.Value.ConvertTo(PhysicalUnit.Centimeter).Width.Should().BeApproximately(25.4, 1e-9);
        canvas.PhysicalDimensions!.MillimetersPerCanvasUnit.Should().BeApproximately(0.0635, 1e-9);
    }

    [Theory]
    [InlineData(IiifPresentationVersion.V3_0)]
    [InlineData(IiifPresentationVersion.V2_1)]
    public void Serialize_ThenDeserialize_KeepsTheService(IiifPresentationVersion version)
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Map")).AddItem(CreateCanvas().SetPhysicalDimensions(0.0025, PhysicalUnit.Inch));
        var options = new IiifSerializerOptions(version);

        var json = IiifSerializer.Serialize(manifest, options);
        var read = IiifSerializer.DeserializeManifest(json);
        var writtenAgain = IiifSerializer.Serialize(read, options);

        foreach (var text in new[] { json, writtenAgain })
        {
            var service = JObject.Parse(text).Descendants().OfType<JObject>().Single(x => (string?)x["profile"] == "http://iiif.io/api/annex/services/physdim");
            service["@context"]!.ToString().Should().Be("http://iiif.io/api/annex/services/physdim/1/context.json");
            ((double)service["physicalScale"]!).Should().Be(0.0025);
            ((string?)service["physicalUnits"]).Should().Be("in");
        }

        read.Items.OfType<Canvas>().Single().PhysicalDimensions!.PhysicalScale.Should().Be(0.0025);
        read.Items.OfType<Canvas>().Single().PhysicalDimensions!.PhysicalUnits.Should().Be(PhysicalUnit.Inch);
    }

    [Fact]
    public void Serialize_WithoutId_WritesOnlyWhatTheSpecificationDefines()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Map")).AddItem(CreateCanvas().SetPhysicalDimensions(0.5, PhysicalUnit.Millimeter));

        var service = (JObject)JObject.Parse(IiifSerializer.Serialize(manifest))["items"]![0]!["service"]![0]!;

        service.Properties().Select(x => x.Name).Should().BeEquivalentTo("@context", "profile", "physicalScale", "physicalUnits");
    }

    [Theory]
    [InlineData("""{ "profile": "http://iiif.io/api/annex/services/physdim", "physicalScale": 2, "physicalUnits": "MM" }""", 2, "mm")]
    [InlineData("""{ "profile": "https://iiif.io/api/annex/services/physdim/", "physicalScale": 0.1, "physicalUnits": "cm", "id": "https://example.org/size" }""", 0.1, "cm")]
    public void PhysicalDimensions_FromJson_ReadsVariants(string service, double scale, string unit)
    {
        var dimensions = ReadCanvas(OtherService, service).PhysicalDimensions!;

        dimensions.PhysicalScale.Should().Be(scale);
        dimensions.PhysicalUnits.Value.Should().Be(unit);
    }

    [Theory]
    [InlineData("""{ "profile": "http://iiif.io/api/annex/services/physdim", "physicalUnits": "mm" }""")]
    [InlineData("""{ "profile": "http://iiif.io/api/annex/services/physdim", "physicalScale": 0, "physicalUnits": "mm" }""")]
    [InlineData("""{ "profile": "http://iiif.io/api/annex/services/physdim", "physicalScale": "wide", "physicalUnits": "mm" }""")]
    [InlineData("""{ "profile": "http://iiif.io/api/annex/services/physdim", "physicalScale": 1, "physicalUnits": "furlong" }""")]
    [InlineData(OtherService)]
    public void PhysicalDimensions_MissingOrInvalid_IsNull(string service)
    {
        var canvas = ReadCanvas(service);

        canvas.PhysicalDimensions.Should().BeNull();
        canvas.PhysicalSize.Should().BeNull();
    }

    [Fact]
    public void SetPhysicalDimensions_OnCanvasFromJson_ReplacesOnlyThatService()
    {
        var canvas = ReadCanvas(OtherService, """{ "profile": "http://iiif.io/api/annex/services/physdim", "physicalScale": 2, "physicalUnits": "mm" }""");

        canvas.SetPhysicalDimensions(3, PhysicalUnit.Centimeter);

        canvas.Service.Should().HaveCount(2);
        canvas.Service.OfType<SearchService>().Should().ContainSingle();
        canvas.PhysicalDimensions!.PhysicalScale.Should().Be(3);

        canvas.RemovePhysicalDimensions().PhysicalDimensions.Should().BeNull();
        canvas.Service.Should().ContainSingle().Which.Should().BeOfType<SearchService>();
    }

    [Fact]
    public void SetPhysicalDimensions_Should_BeTrackedAsChange()
    {
        var canvas = ReadCanvas(OtherService);
        canvas.AcceptChanges();

        canvas.SetPhysicalDimensions(3, PhysicalUnit.Centimeter);

        canvas.HasChanges.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Constructor_WithInvalidScale_Throws(double scale)
    {
        var create = () => new PhysicalDimensionsService(scale, PhysicalUnit.Inch);

        create.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static Canvas CreateCanvas()
    {
        return new Canvas("https://example.org/canvas/1", new Label("1"), 6000, 4000);
    }

    private static Canvas ReadCanvas(params string[] services)
    {
        return IiifSerializer.DeserializeManifest($$"""
            {
              "@context": "http://iiif.io/api/presentation/3/context.json",
              "id": "https://example.org/manifest", "type": "Manifest", "label": { "en": ["Map"] },
              "items": [{ "id": "https://example.org/canvas/1", "type": "Canvas", "width": 4000, "height": 6000, "service": [{{string.Join(",", services)}}], "items": [] }]
            }
            """).Items.OfType<Canvas>().Single();
    }
}
