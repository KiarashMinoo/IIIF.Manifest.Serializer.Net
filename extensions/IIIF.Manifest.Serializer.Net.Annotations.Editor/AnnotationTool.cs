namespace IIIF.Manifests.Serializer.Extensions;

/// <summary>What the user draws with an <see cref="AnnotationDrawing" />.</summary>
public enum AnnotationTool
{
    /// <summary>Nothing. Dragging moves the content, and clicks select, as usual.</summary>
    None,

    /// <summary>Dragging draws a rectangle.</summary>
    Rectangle,

    /// <summary>
    ///     Every click adds a corner. Clicking the first corner again, or double-clicking, finishes the polygon.
    /// </summary>
    Polygon
}
