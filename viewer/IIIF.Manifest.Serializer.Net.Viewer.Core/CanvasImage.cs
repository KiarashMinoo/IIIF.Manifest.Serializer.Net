using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties.Services;
using PaintingAnnotation = IIIF.Manifests.Serializer.Nodes.Contents.Annotation.Annotation;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     An image painted onto a canvas.
/// </summary>
/// <param name="Annotation">The painting annotation.</param>
/// <param name="Resource">The image resource.</param>
/// <param name="Service">The image's Image API service, or null for a plain image file.</param>
/// <param name="Bounds">
///     The area the image fills, in canvas coordinates: the region the annotation targets, or the whole canvas.
/// </param>
public sealed record CanvasImage(PaintingAnnotation Annotation, ImageResource Resource, Service? Service, ContentRegion Bounds);
