using System.Linq;
using System.Reflection;
using AwesomeAssertions;
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.ImageServer;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;
using Xunit;

namespace IIIF.Manifests.Serializer.ArchTests;

/// <summary>
///     Guards the solution's known-good assembly reference graph: the core SDK never depends on any
///     extension, and the extension packages only depend on each other in the one direction they
///     actually need (Georeference reuses navPlace's <c>NavPlace</c>/<c>Feature</c> FeatureCollection
///     shape for its Annotation body, so Georeference -&gt; NavPlace is expected and allowed; nothing
///     else cross-references). A `dotnet build` would already refuse a genuine circular
///     <c>ProjectReference</c>, so this is a regression guard against a *new*, one-directional but
///     architecturally-wrong reference being added later (e.g. TextGranularity accidentally depending
///     on NavPlace), not a check that could ever catch a true build-breaking cycle.
/// </summary>
public class AssemblyDependencyTests
{
    private static readonly Assembly CoreAssembly = typeof(Manifest).Assembly;
    private static readonly Assembly NavPlaceAssembly = typeof(NavPlace).Assembly;
    private static readonly Assembly GeoreferenceAssembly = typeof(GeoreferenceAnnotation).Assembly;
    private static readonly Assembly TextGranularityAssembly = typeof(TextGranularity).Assembly;
    private static readonly Assembly PhysicalDimensionsAssembly = typeof(PhysicalDimensionsService).Assembly;
    private static readonly Assembly ScaleBarAssembly = typeof(ScaleBar).Assembly;
    private static readonly Assembly AnnotationOverlayAssembly = typeof(AnnotationOverlay).Assembly;
    private static readonly Assembly RegionLinkAssembly = typeof(ContentLink).Assembly;
    private static readonly Assembly ViewerCoreAssembly = typeof(ImageTileSource).Assembly;
    private static readonly Assembly ViewerSkiaAssembly = typeof(ImageRenderer).Assembly;
    private static readonly Assembly EditorCoreAssembly = typeof(ResourceTree).Assembly;

    [Fact]
    public void CoreAssembly_Should_NotReferenceAnyExtension()
    {
        var referenced = ReferencedNames(CoreAssembly);

        referenced.Should().NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.NavPlace"))
            .And.NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.Georeference"))
            .And.NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.TextGranularity"))
            .And.NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.PhysicalDimensions"))
            .And.NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.Annotations"));
    }

    [Fact]
    public void NavPlaceAssembly_Should_OnlyReferenceCore()
    {
        var referenced = ReferencedNames(NavPlaceAssembly);

        referenced.Should().NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.Georeference"))
            .And.NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.TextGranularity"));
    }

    [Fact]
    public void TextGranularityAssembly_Should_OnlyReferenceCore()
    {
        var referenced = ReferencedNames(TextGranularityAssembly);

        referenced.Should().NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.NavPlace"))
            .And.NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.Georeference"));
    }

    [Fact]
    public void GeoreferenceAssembly_Should_NotReferenceTextGranularity()
    {
        var referenced = ReferencedNames(GeoreferenceAssembly);

        referenced.Should().NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.TextGranularity"));
    }

    [Fact]
    public void PhysicalDimensionsAssembly_Should_OnlyReferenceCore()
    {
        ReferencedNames(PhysicalDimensionsAssembly).Should().BeSubsetOf(["netstandard", "Newtonsoft.Json", "IIIF.Manifest.Serializer.Net"]);
    }

    /// <summary>The scale bar, the annotation overlay, and the region links are plug-ins: they know the viewers, and the viewers don't know them.</summary>
    [Fact]
    public void ViewerAssemblies_Should_NotReferenceThePlugIns()
    {
        new[] { ViewerCoreAssembly, ViewerSkiaAssembly, EditorCoreAssembly }
            .SelectMany(ReferencedNames)
            .Should().NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.PhysicalDimensions"))
            .And.NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.Annotations"))
            .And.NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.ContentState"));
    }

    [Fact]
    public void RegionLinkAssembly_Should_OnlyReferenceCoreAndTheViewers()
    {
        ReferencedNames(RegionLinkAssembly).Should().BeSubsetOf(
            ["netstandard", "Newtonsoft.Json", "IIIF.Manifest.Serializer.Net", "IIIF.Manifest.Serializer.Net.Viewer.Core", "IIIF.Manifest.Serializer.Net.Viewer.Skia", "SkiaSharp"]);
    }

    [Fact]
    public void AnnotationOverlayAssembly_Should_OnlyReferenceCoreAndTheViewers()
    {
        ReferencedNames(AnnotationOverlayAssembly).Should().BeSubsetOf(
            ["netstandard", "IIIF.Manifest.Serializer.Net", "IIIF.Manifest.Serializer.Net.Viewer.Core", "IIIF.Manifest.Serializer.Net.Viewer.Skia", "SkiaSharp"]);
    }

    [Fact]
    public void CoreAndExtensionAssemblies_Should_NotReferenceViewer()
    {
        new[] { CoreAssembly, NavPlaceAssembly, GeoreferenceAssembly, TextGranularityAssembly, PhysicalDimensionsAssembly }
            .SelectMany(ReferencedNames)
            .Should().NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.Viewer"));
    }

    [Fact]
    public void ViewerCoreAssembly_Should_OnlyReferenceCoreAndTheStandardLibrary()
    {
        ReferencedNames(ViewerCoreAssembly).Should().BeEquivalentTo("netstandard", "IIIF.Manifest.Serializer.Net");
    }

    [Fact]
    public void ViewerSkiaAssembly_Should_NotReferenceAnyUiFramework()
    {
        ReferencedNames(ViewerSkiaAssembly).Should().BeSubsetOf(
            ["netstandard", "IIIF.Manifest.Serializer.Net", "IIIF.Manifest.Serializer.Net.Viewer.Core", "SkiaSharp"]);
    }

    [Fact]
    public void OtherAssemblies_Should_NotReferenceTheEditor()
    {
        new[] { CoreAssembly, NavPlaceAssembly, GeoreferenceAssembly, TextGranularityAssembly, PhysicalDimensionsAssembly, ScaleBarAssembly, AnnotationOverlayAssembly, RegionLinkAssembly, ViewerCoreAssembly, ViewerSkiaAssembly }
            .SelectMany(ReferencedNames)
            .Should().NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.Editor"));
    }

    [Fact]
    public void EditorCoreAssembly_Should_OnlyReferenceCoreAndViewerCore()
    {
        ReferencedNames(EditorCoreAssembly).Should().BeSubsetOf(["netstandard", "IIIF.Manifest.Serializer.Net", "IIIF.Manifest.Serializer.Net.Viewer.Core"]);
    }

    /// <summary>The MCP server is a program, and its dependencies are not for applications that only use the SDK.</summary>
    [Fact]
    public void OtherAssemblies_Should_NotReferenceTheMcpServer()
    {
        new[] { CoreAssembly, NavPlaceAssembly, GeoreferenceAssembly, TextGranularityAssembly, PhysicalDimensionsAssembly, ScaleBarAssembly, AnnotationOverlayAssembly, RegionLinkAssembly, ViewerCoreAssembly, ViewerSkiaAssembly, EditorCoreAssembly }
            .SelectMany(ReferencedNames)
            .Should().NotContain(n => n.StartsWith("IIIF.Manifest.Serializer.Net.Mcp"))
            .And.NotContain(n => n.StartsWith("ModelContextProtocol"));
    }

    /// <summary>An application can serve images without the SDK, and use the SDK without serving images.</summary>
    [Fact]
    public void ImageServer_Should_BeIndependentOfAllOtherAssemblies()
    {
        ReferencedNames(typeof(IiifImageServer).Assembly).Should().NotContain(n => n.StartsWith("IIIF."));
        new[] { CoreAssembly, NavPlaceAssembly, GeoreferenceAssembly, TextGranularityAssembly, PhysicalDimensionsAssembly, ScaleBarAssembly, AnnotationOverlayAssembly, RegionLinkAssembly, ViewerCoreAssembly, ViewerSkiaAssembly, EditorCoreAssembly }
            .SelectMany(ReferencedNames)
            .Should().NotContain("IIIF.Manifest.Serializer.Net.ImageServer");
    }

    private static string[] ReferencedNames(Assembly assembly)
    {
        return assembly.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToArray();
    }
}