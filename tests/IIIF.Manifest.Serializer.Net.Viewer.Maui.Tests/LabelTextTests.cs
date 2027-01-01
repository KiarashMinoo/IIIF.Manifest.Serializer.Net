using System;
using System.Globalization;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Properties;
using Xunit;

namespace IIIF.Manifests.Serializer.Viewer.Maui.Tests;

public class LabelTextTests
{
    [Theory]
    [InlineData("de-AT", "Anmelden")]
    [InlineData("en", "Log in")]
    [InlineData("fa", "?")]
    public void Get_Should_PickTheLanguageOfTheUser(string culture, string expected)
    {
        Label[] labels = [new("Log in", "en-GB"), new("Anmelden", "de"), new("?", "none")];

        LabelText.Get(labels, CultureInfo.GetCultureInfo(culture)).Should().Be(expected);
    }

    [Fact]
    public void Get_Should_TurnHtmlIntoText()
    {
        Label[] labels = [new("""<p>Accept the <a class="x" href="https://example.org/terms">terms</a>&nbsp;&amp; go<br>on, if 1 < 2</p><script>""")];

        LabelText.Get(labels).Should().Be($"Accept the terms (https://example.org/terms)\u00a0& go{Environment.NewLine}on, if 1 < 2");
    }

    [Fact]
    public void Get_Should_ReturnAnEmptyText_WhenThereIsNoLabel()
    {
        LabelText.Get([]).Should().BeEmpty();
    }
}
