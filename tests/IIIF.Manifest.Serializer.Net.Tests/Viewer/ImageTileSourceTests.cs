using System.Linq;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Tests.Viewer;

public class ImageTileSourceTests
{
    private const string Id = "https://example.org/iiif/page1";

    private static string InfoJsonV2(string profile, string extra = "")
    {
        return $$"""
                 {
                   "@context": "http://iiif.io/api/image/2/context.json",
                   "@id": "{{Id}}",
                   "protocol": "http://iiif.io/api/image",
                   "width": 6000, "height": 4000,
                   "profile": {{profile}}{{extra}}
                 }
                 """;
    }

    private static string InfoJsonV3(string level, string extra = "")
    {
        return $$"""
                 {
                   "@context": "http://iiif.io/api/image/3/context.json",
                   "id": "{{Id}}",
                   "type": "ImageService3",
                   "protocol": "http://iiif.io/api/image",
                   "profile": "{{level}}",
                   "width": 6000, "height": 4000{{extra}}
                 }
                 """;
    }

    private const string Level2V2 = """["http://iiif.io/api/image/2/level2.json"]""";
    private const string Level0V2 = """["http://iiif.io/api/image/2/level0.json"]""";
    private const string Tiles = """, "tiles": [{ "width": 512, "scaleFactors": [1, 2, 4, 8, 16] }]""";
    private const string Sizes = """, "sizes": [{ "width": 3000, "height": 2000 }, { "width": 150, "height": 100 }, { "width": 600, "height": 400 }]""";

    [Fact]
    public void FromInfoJson_V3Tiled_Should_BuildPyramid()
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level2", Tiles + Sizes));

        source.Id.Should().Be(Id);
        source.Size.Should().Be(new PixelSize(6000, 4000));
        source.Version.Should().Be(ImageApiVersion.V3);
        source.ComplianceLevel.Should().Be(ImageApiComplianceLevel.Level2);
        source.IsTiled.Should().BeTrue();
        source.Levels.Select(x => (x.ScaleFactor, x.Size.Width, x.Size.Height, x.Columns, x.Rows)).Should().Equal(
            (1, 6000, 4000, 12, 8),
            (2, 3000, 2000, 6, 4),
            (4, 1500, 1000, 3, 2),
            (8, 750, 500, 2, 1),
            (16, 375, 250, 1, 1));
        source.Renditions.Select(x => x.Size.Width).Should().Equal(150, 600, 3000);
    }

    [Theory]
    [InlineData(1, 0, 0, "0,0,512,512/512,512")]
    [InlineData(1, 11, 7, "5632,3584,368,416/368,416")]
    [InlineData(8, 1, 0, "4096,0,1904,4000/238,500")]
    [InlineData(16, 0, 0, "full/375,250")]
    public void GetTile_V3_Should_UseWidthAndHeight(int scaleFactor, int column, int row, string expected)
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level2", Tiles));

        var tile = source.GetTile(source.Levels.Single(x => x.ScaleFactor == scaleFactor), column, row);

        tile.Url.Should().Be($"{Id}/{expected}/0/default.jpg");
        tile.Key.Should().Be(new TileKey(scaleFactor, column, row));
    }

    [Theory]
    [InlineData(1, 0, 0, "0,0,512,512/512,")]
    [InlineData(8, 1, 0, "4096,0,1904,4000/238,")]
    [InlineData(16, 0, 0, "full/375,")]
    public void GetTile_V2_Should_UseWidthOnly(int scaleFactor, int column, int row, string expected)
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV2(Level2V2, Tiles));

        var tile = source.GetTile(source.Levels.Single(x => x.ScaleFactor == scaleFactor), column, row);

        source.Version.Should().Be(ImageApiVersion.V2);
        tile.Url.Should().Be($"{Id}/{expected}/0/default.jpg");
    }

    [Fact]
    public void GetTile_Should_RoundEdgeTileSizeUp()
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level1", Tiles).Replace("6000", "1025").Replace("4000", "1023"));

        var tile = source.GetTile(source.Levels[1], 1, 0);

        tile.Region.Should().Be(new PixelRegion(1024, 0, 1, 1023));
        tile.Size.Should().Be(new PixelSize(1, 512));
    }

    [Theory]
    [InlineData(true, "full/max")]
    [InlineData(false, "full/full")]
    public void GetTile_Should_UseSizeKeyword_WhenOneTileIsTheFullImage(bool v3, string expected)
    {
        var json = (v3 ? InfoJsonV3("level2", Tiles) : InfoJsonV2(Level2V2, Tiles)).Replace("6000", "300").Replace("4000", "200");
        var source = ImageTileSource.FromInfoJson(json);

        source.GetTile(source.Levels[0], 0, 0).Url.Should().Be($"{Id}/{expected}/0/default.jpg");
    }

    [Fact]
    public void Levels_Should_SupportNonSquareAndMixedTileDescriptions()
    {
        const string tiles = """, "tiles": [{ "width": 1024, "height": 256, "scaleFactors": [4, 1] }, { "width": 512, "scaleFactors": [2, 4] }]""";

        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level2", tiles));

        source.Levels.Select(x => (x.ScaleFactor, x.TileSize)).Should().Equal(
            (1, new PixelSize(1024, 256)), (2, new PixelSize(512, 512)), (4, new PixelSize(1024, 256)));
    }

    [Fact]
    public void Level0WithTiles_Should_BeTiled()
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level0", Tiles));

        source.ComplianceLevel.Should().Be(ImageApiComplianceLevel.Level0);
        source.IsTiled.Should().BeTrue();
        source.Renditions.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true, "150,100", "600,400", "3000,2000", "max")]
    [InlineData(false, "150,", "600,", "3000,", "full")]
    public void Level0WithoutTiles_Should_OfferRenditionsSmallestFirst(bool v3, params string[] expectedSizes)
    {
        var source = ImageTileSource.FromInfoJson(v3 ? InfoJsonV3("level0", Sizes) : InfoJsonV2(Level0V2, Sizes));

        source.IsTiled.Should().BeFalse();
        source.Renditions.Select(x => x.Url).Should().Equal(expectedSizes.Select(x => $"{Id}/full/{x}/0/default.jpg"));
        source.Renditions[^1].Size.Should().Be(new PixelSize(6000, 4000));
        source.Invoking(x => x.SelectLevel(1)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Level0WithNothingListed_Should_FallBackToTheWholeImage()
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level0"));

        source.Renditions.Should().Equal(new ImageRendition(new PixelSize(6000, 4000), $"{Id}/full/max/0/default.jpg"));
    }

    [Fact]
    public void Renditions_Should_RespectServerLimits()
    {
        const string limits = """, { "maxWidth": 3000 }]""";

        var v3 = ImageTileSource.FromInfoJson(InfoJsonV3("level0", """, "maxWidth": 1500"""));
        var v3Area = ImageTileSource.FromInfoJson(InfoJsonV3("level0", """, "maxArea": 6000000"""));
        var v2 = ImageTileSource.FromInfoJson(InfoJsonV2(Level0V2.Replace("]", limits)));
        var v2Sizes = ImageTileSource.FromInfoJson(InfoJsonV2(Level0V2.Replace("]", limits), Sizes));

        v3.Renditions.Should().Equal(new ImageRendition(new PixelSize(1500, 1000), $"{Id}/full/max/0/default.jpg"));
        v3Area.Renditions.Should().ContainSingle().Which.Size.Should().Be(new PixelSize(3000, 2000));
        v2.Renditions.Should().Equal(new ImageRendition(new PixelSize(3000, 2000), $"{Id}/full/max/0/default.jpg"));
        v2Sizes.Renditions.Select(x => x.Size.Width).Should().Equal(150, 600, 3000);
    }

    [Fact]
    public void Level1WithoutTiles_Should_UseFallbackTiles()
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level1"));

        source.Levels.Select(x => x.ScaleFactor).Should().Equal(1, 2, 4, 8, 16);
        // "w,h" is only optional at 3.0 level 1, "w," is guaranteed.
        source.GetTile(source.Levels[1], 0, 0).Url.Should().Be($"{Id}/0,0,1024,1024/512,/0/default.jpg");
    }

    [Theory]
    [InlineData("level2", "")]
    [InlineData("level1", """, "extraFeatures": ["sizeByWh"]""")]
    [InlineData("level0", """, "extraFeatures": ["regionByPx", "sizeByWh"]""")]
    public void FallbackTiles_Should_UseCanonicalSize_WhenSupported(string level, string extra)
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV3(level, extra));

        source.GetTile(source.Levels[0], 0, 0).Url.Should().Be($"{Id}/0,0,512,512/512,512/0/default.jpg");
    }

    [Fact]
    public void FallbackTiles_Should_StayWithinServerLimits()
    {
        var byWidth = ImageTileSource.FromInfoJson(InfoJsonV3("level2", """, "maxWidth": 400"""));
        var byArea = ImageTileSource.FromInfoJson(InfoJsonV3("level2", """, "maxArea": 10000"""));

        byWidth.Levels[0].TileSize.Should().Be(new PixelSize(400, 400));
        byArea.Levels[0].TileSize.Should().Be(new PixelSize(100, 100));
    }

    [Theory]
    [InlineData(4, 1)]
    [InlineData(1, 1)]
    [InlineData(0.51, 1)]
    [InlineData(0.5, 2)]
    [InlineData(0.3, 2)]
    [InlineData(0.01, 16)]
    public void SelectLevel_Should_PickSmallestSharpLevel(double scale, int expectedScaleFactor)
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level2", Tiles));

        source.SelectLevel(scale).ScaleFactor.Should().Be(expectedScaleFactor);
    }

    [Theory]
    [InlineData(0.01, 150)]
    [InlineData(0.1, 600)]
    [InlineData(0.11, 3000)]
    [InlineData(2, 6000)]
    public void SelectRendition_Should_PickSmallestSharpRendition(double scale, int expectedWidth)
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level0", Sizes));

        source.SelectRendition(scale)!.Size.Width.Should().Be(expectedWidth);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void SelectLevel_Should_RejectInvalidScale(double scale)
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level2", Tiles));

        source.Invoking(x => x.SelectLevel(scale)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void GetTiles_Should_ReturnOnlyVisibleTiles_RowByRow()
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level2", Tiles));

        var tiles = source.GetTiles(source.Levels[0], new PixelRegion(500, 512, 100, 513));

        tiles.Select(x => (x.Key.Column, x.Key.Row)).Should().Equal((0, 1), (1, 1), (0, 2), (1, 2));
    }

    [Fact]
    public void GetTiles_Should_ClampViewportToTheImage()
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level2", Tiles));

        source.GetTiles(source.Levels[2], new PixelRegion(-100, -100, int.MaxValue, int.MaxValue)).Should().HaveCount(6);
        source.GetTiles(source.Levels[0], new PixelRegion(6000, 0, 100, 100)).Should().BeEmpty();
        source.GetTiles(source.Levels[0], new PixelRegion(-100, 0, 100, 100)).Should().BeEmpty();
    }

    [Fact]
    public void GetTile_Should_RejectForeignLevelsAndPositions()
    {
        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level2", Tiles));
        var other = ImageTileSource.FromInfoJson(InfoJsonV3("level2", Tiles).Replace("6000", "7000"));

        source.Invoking(x => x.GetTile(other.Levels[0], 0, 0)).Should().Throw<ArgumentException>();
        source.Invoking(x => x.GetTile(x.Levels[0], 12, 0)).Should().Throw<ArgumentOutOfRangeException>();
        source.Invoking(x => x.GetTile(x.Levels[0], 0, -1)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData("image/webp", "webp")]
    [InlineData("webp", "webp")]
    [InlineData("image/tiff", "tif")]
    [InlineData("image/jpeg", "jpg")]
    public void Options_Should_SetFormatAndQuality(string format, string extension)
    {
        var options = new TileSourceOptions { Format = format, Quality = ImageQuality.Gray };

        var source = ImageTileSource.FromInfoJson(InfoJsonV3("level2", Tiles), options);

        source.GetTile(source.Levels[4], 0, 0).Url.Should().Be($"{Id}/full/375,250/0/gray.{extension}");
    }

    [Fact]
    public void FromInfoJson_Should_RejectMissingDimensions()
    {
        var act = () => ImageTileSource.FromInfoJson($$"""{ "id": "{{Id}}", "type": "ImageService3", "profile": "level2" }""");

        act.Should().Throw<ArgumentException>().WithMessage("*width and height*");
    }

    [Fact]
    public void FromInfoJson_Should_RejectImageApi1()
    {
        var act = () => ImageTileSource.FromInfoJson($$"""
                                                       {
                                                         "@context": "http://library.stanford.edu/iiif/image-api/1.1/context.json", "@id": "{{Id}}", "width": 10, "height": 10,
                                                         "profile": "http://library.stanford.edu/iiif/image-api/1.1/compliance.html#level1"
                                                       }
                                                       """);

        act.Should().Throw<NotSupportedException>();
    }
}
