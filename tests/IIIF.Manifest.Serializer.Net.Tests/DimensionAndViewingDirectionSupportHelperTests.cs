using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties.Interfaces;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Tests;

/// <summary>
///     <see cref="IDimenssionSupportHelper" /> and <see cref="IViewingDirectionSupportHelper" /> are the
///     shared JSON-read helpers behind the hand-rolled legacy 2.x converters (they read a "height"/
///     "width"/"viewingDirection" token off a raw <see cref="JToken" /> and apply it via the target's own
///     fluent setter, or directly where the interface has none).
/// </summary>
public class DimensionAndViewingDirectionSupportHelperTests
{
    [Fact]
    public void SetHeight_Should_ApplyTheHeightTokenWhenPresent()
    {
        var canvas = new Canvas("https://example.org/canvas/1", new Label("p1"), 1, 1);
        var element = JObject.Parse("""{"height": 2000}""");

        canvas.SetHeight(element);

        canvas.Height.Should().Be(2000);
    }

    [Fact]
    public void SetWidth_Should_ApplyTheWidthTokenWhenPresent()
    {
        var canvas = new Canvas("https://example.org/canvas/1", new Label("p1"), 1, 1);
        var element = JObject.Parse("""{"width": 1500}""");

        canvas.SetWidth(element);

        canvas.Width.Should().Be(1500);
    }

    [Fact]
    public void SetViewingDirection_Should_ApplyTheViewingDirectionTokenWhenPresent()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Test"));
        var element = JObject.Parse("""{"viewingDirection": "right-to-left"}""");

        manifest.SetViewingDirection(element);

        manifest.ViewingDirection!.Value.Should().Be("right-to-left");
    }

    [Fact]
    public void SetViewingDirection_Should_LeaveViewingDirectionNull_WhenTokenMissing()
    {
        var manifest = new Manifest("https://example.org/manifest", new Label("Test"));
        var element = JObject.Parse("{}");

        manifest.SetViewingDirection(element);

        manifest.ViewingDirection.Should().BeNull();
    }
}