using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Choice;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Shared.Content.Resources;
using IIIF.Manifests.Serializer.Shared.Selectors;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Finds the images on a canvas.
/// </summary>
public static class CanvasImageExtensions
{
    /// <summary>
    ///     Returns the images painted onto the canvas, in document order. Of a <see cref="Choice" />, only the
    ///     first item is returned, which is the default one per the Presentation API.
    /// </summary>
    public static IReadOnlyList<CanvasImage> GetPaintedImages(this Canvas canvas)
    {
        if (canvas is null) throw new ArgumentNullException(nameof(canvas));

        return (from page in canvas.Items.OfType<AnnotationPage>()
            from annotation in page.Items.OfType<Annotation>()
            where annotation.Motivation is "painting" or "sc:painting"
            from body in annotation.Bodies
            let image = FindImage(body)
            where image is not null
            select new CanvasImage(annotation, image, FindService(image), GetBounds(annotation, canvas))).ToList().AsReadOnly();
    }

    private static ContentRegion GetBounds(Annotation annotation, Canvas canvas)
    {
        var size = CanvasGeometry.GetSize(canvas);
        var target = annotation.Targets.FirstOrDefault();
        var fragment = (target?.Selector as FragmentSelector)?.Value ?? CanvasGeometry.SplitFragment(target?.SourceId ?? string.Empty).Fragment;
        return CanvasGeometry.ParseRegion(fragment, canvas) ?? new ContentRegion(0, 0, size.Width, size.Height);
    }

    private static ImageResource? FindImage(IBaseResource? body)
    {
        return body switch
        {
            ImageResource image => image,
            SpecificResource specificResource => FindImage(specificResource.Source),
            Choice choice => FindImage(choice.Items.FirstOrDefault()),
            _ => null
        };
    }

    private static Service? FindService(ImageResource image)
    {
        return image.Service.OfType<Service>().Where(ImageServiceDescriptor.IsImageService).OrderByDescending(ImageServiceDescriptor.GetVersion).FirstOrDefault();
    }
}
