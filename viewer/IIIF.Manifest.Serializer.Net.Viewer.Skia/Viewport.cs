namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     What part of the content is on screen, and how large. An immutable snapshot, so it can be handed to
///     another thread.
/// </summary>
/// <param name="X">Content X coordinate at the left edge of the view.</param>
/// <param name="Y">Content Y coordinate at the top edge of the view.</param>
/// <param name="Scale">Screen pixels per content unit.</param>
/// <param name="Width">Width of the view in screen pixels.</param>
/// <param name="Height">Height of the view in screen pixels.</param>
public readonly record struct Viewport(double X, double Y, double Scale, double Width, double Height)
{
    /// <summary>Whether there is nothing to show, as before the view has been laid out.</summary>
    public bool IsEmpty => !(Scale > 0 && Width > 0 && Height > 0);

    /// <summary>The visible area in content coordinates. It may extend beyond the content.</summary>
    public ContentRegion VisibleRegion => IsEmpty ? default : new ContentRegion(X, Y, Width / Scale, Height / Scale);

    /// <summary>Converts a position in the view to content coordinates, e.g. to find what was clicked.</summary>
    /// <exception cref="InvalidOperationException">The viewport is empty.</exception>
    public ContentPoint ToContent(double screenX, double screenY)
    {
        if (IsEmpty) throw new InvalidOperationException("The viewport is empty.");

        return new ContentPoint(X + screenX / Scale, Y + screenY / Scale);
    }
}
