using IIIF.Manifests.Serializer.ImageServer;

namespace IIIF.Manifests.Serializer.Tests.ImageServer;

public class ImageRequestTests
{
    private static ImageRequest Parse(string path, int version = 3, int maxSideLength = 500)
    {
        var parts = path.Split('/');
        return ImageRequest.Parse((ImageApiVersion)version, new ImageSize(600, 400), maxSideLength, parts[0], parts[1], parts[2], parts[3]);
    }

    [Theory]
    [InlineData("full", 0, 0, 600, 400)]
    [InlineData("square", 100, 0, 400, 400)]
    [InlineData("125,15,120,140", 125, 15, 120, 140)]
    [InlineData("500,300,2147483647,2147483647", 500, 300, 100, 100)]
    [InlineData("pct:50,25,10.5,50", 300, 100, 63, 200)]
    [InlineData("pct:50,50,100,100", 300, 200, 300, 200)]
    public void Parse_Region_IsInsideOfTheImage(string region, int x, int y, int width, int height)
    {
        var request = Parse($"{region}/1,1/0/default.jpg");

        (request.X, request.Y, request.Region).Should().Be((x, y, new ImageSize(width, height)));
    }

    [Theory]
    [InlineData("max", 500, 333)]
    [InlineData("^max", 500, 333)]
    [InlineData("300,", 300, 200)]
    [InlineData(",100", 150, 100)]
    [InlineData("1,", 1, 1)]
    [InlineData("pct:50", 300, 200)]
    [InlineData("225,100", 225, 100)]
    [InlineData("!225,100", 150, 100)]
    [InlineData("!9999,9999", 500, 333)]
    public void Parse_Size_FollowsTheSpecification(string size, int width, int height)
    {
        Parse($"full/{size}/0/default.jpg").Size.Should().Be(new ImageSize(width, height));
    }

    [Theory]
    [InlineData("max", 60, 40)]
    [InlineData("!120,120", 60, 40)]
    [InlineData("^max", 500, 333)]
    [InlineData("^120,", 120, 80)]
    [InlineData("^pct:200", 120, 80)]
    [InlineData("^!120,120", 120, 80)]
    [InlineData("^120,120", 120, 120)]
    public void Parse_Size_OnlyEnlargesWhenAsked(string size, int width, int height)
    {
        Parse($"0,0,60,40/{size}/0/default.jpg").Size.Should().Be(new ImageSize(width, height));
    }

    [Theory]
    [InlineData("0,0,60,40/full/0/default.jpg", 60)]
    [InlineData("0,0,60,40/max/0/default.jpg", 60)]
    [InlineData("full/300,/0/default.jpg", 300)]
    public void Parse_Version2_KnowsItsKeywords(string path, int width)
    {
        Parse(path, 2).Size.Width.Should().Be(width);
    }

    [Fact]
    public void Parse_SameImageInDifferentWords_IsEqual()
    {
        Parse("full/300,/0/default.jpg").Should().Be(Parse("0,0,600,400/pct:50/360/color.jpg"));
    }

    [Theory]
    [InlineData("600,0,10,10/max/0/default.jpg")]
    [InlineData("0,0,0,10/max/0/default.jpg")]
    [InlineData("-1,0,10,10/max/0/default.jpg")]
    [InlineData("0,0,10/max/0/default.jpg")]
    [InlineData("99999999999,0,10,10/max/0/default.jpg")]
    [InlineData("pct:NaN,0,10,10/max/0/default.jpg")]
    [InlineData("pct:100,0,10,10/max/0/default.jpg")]
    [InlineData("pct:0,0,1e1,10/max/0/default.jpg")]
    [InlineData("full/full/0/default.jpg")]
    [InlineData("full/0,/0/default.jpg")]
    [InlineData("full/,/0/default.jpg")]
    [InlineData("full/!100,/0/default.jpg")]
    [InlineData("full/pct:0.01/0/default.jpg")]
    [InlineData("full/501,/0/default.jpg")]
    [InlineData("full/^2000000000,/0/default.jpg")]
    [InlineData("0,0,1,400/^400,/0/default.jpg")]
    [InlineData("0,0,60,40/61,/0/default.jpg")]
    [InlineData("0,0,60,40/pct:101/0/default.jpg")]
    [InlineData("full/max/45/default.jpg")]
    [InlineData("full/max/-90/default.jpg")]
    [InlineData("full/max/0/default")]
    [InlineData("full/max/0/default.tif")]
    [InlineData("full/max/0/sepia.jpg")]
    public void Parse_InvalidRequest_IsABadRequest(string path)
    {
        FluentActions.Invoking(() => Parse(path)).Should().Throw<ImageApiException>().Which.StatusCode.Should().Be(400);
    }

    [Theory]
    [InlineData("full/full/0/default.jpg")]
    [InlineData("0,0,60,40/^120,/0/default.jpg")]
    public void Parse_Version2_RefusesLargerSizes(string path)
    {
        FluentActions.Invoking(() => Parse(path, 2)).Should().Throw<ImageApiException>().Which.StatusCode.Should().Be(400);
    }
}
