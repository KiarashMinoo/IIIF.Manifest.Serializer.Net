using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     Something found at a point by <see cref="CanvasHitTester" />: an annotation, or the canvas itself.
/// </summary>
/// <param name="Canvas">The canvas at the point.</param>
/// <param name="Page">The page that holds the annotation; null for the canvas itself.</param>
/// <param name="Annotation">The annotation; null for the canvas itself.</param>
/// <param name="Region">The area it fills, in canvas coordinates. A point annotation has no width and height.</param>
/// <param name="Position">The point, in canvas coordinates.</param>
public sealed record CanvasHit(Canvas Canvas, AnnotationPage? Page, Annotation? Annotation, ContentRegion Region, ContentPoint Position)
{
    /// <summary>What to select: the annotation, or else the canvas.</summary>
    public IBaseItem Item => Annotation is null ? Canvas : Annotation;
}
