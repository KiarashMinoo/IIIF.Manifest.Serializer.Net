using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Textual.Resource;
using IIIF.Manifests.Serializer.Shared.Selectors;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>A finished shape, and how it is stored.</summary>
/// <param name="Canvas">The canvas it is on.</param>
/// <param name="Corners">Its corners, in whole canvas units. They are around an area, not on one line.</param>
/// <param name="IsRectangle">Whether <see cref="Bounds" /> says everything about it.</param>
internal sealed record DrawnShape(Canvas Canvas, IReadOnlyList<ContentPoint> Corners, bool IsRectangle)
{
    private const string Motivation = "commenting";

    /// <summary>The rectangle around it.</summary>
    public ContentRegion Bounds { get; } = GetBounds(Corners);

    /// <summary>Returns the rectangle around points. Without an area, they can't be a shape.</summary>
    public static ContentRegion GetBounds(IReadOnlyList<ContentPoint> points)
    {
        var (left, top) = (points.Min(x => x.X), points.Min(x => x.Y));
        return new ContentRegion(left, top, points.Max(x => x.X) - left, points.Max(x => x.Y) - top);
    }

    /// <summary>Creates the command that adds the shape to its canvas as a comment.</summary>
    public IEditCommand CreateCommand(string text)
    {
        var annotation = new Annotation($"{Canvas.Id}/annotation/{Guid.NewGuid():N}", new TextualBody(text).SetFormat("text/plain"), CreateTarget()).SetMotivation(Motivation);

        // Comments stay together, apart from e.g. the words of a transcription. A page without items stands for one that has
        // to be downloaded. With an item, viewers would take it for complete.
        var page = Canvas.Annotations.FirstOrDefault(x => x.Items.OfType<Annotation>().Any(y => y.Motivations.Contains(Motivation)));
        return page is null
            ? EditCommands.InsertAnnotationPage(Canvas, new AnnotationPage($"{Canvas.Id}/annotations/{Guid.NewGuid():N}").AddItem(annotation))
            : EditCommands.Insert(page, annotation);
    }

    private AnnotationTarget CreateTarget()
    {
        var region = FormattableString.Invariant($"xywh={Bounds.X:0},{Bounds.Y:0},{Bounds.Width:0},{Bounds.Height:0}");
        if (IsRectangle) return new AnnotationTarget($"{Canvas.Id}#{region}");

        // The rectangle is for software that doesn't evaluate outlines, such as the hit test of the editor.
        var path = string.Join(" L", Corners.Select(x => FormattableString.Invariant($"{x.X:0},{x.Y:0}")));
        return new AnnotationTarget(Canvas.Id, "Canvas")
            .SetSelector(new FragmentSelector(region))
            .AddSelector(new SvgSelector($"<svg xmlns=\"http://www.w3.org/2000/svg\"><path d=\"M{path} Z\"/></svg>"));
    }
}
