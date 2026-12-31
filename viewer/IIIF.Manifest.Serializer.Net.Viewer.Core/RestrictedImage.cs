namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     An image the user doesn't have (full) access to.
/// </summary>
/// <param name="Canvas">The canvas it is painted on.</param>
/// <param name="Bounds">
///     The area it would fill, in the content coordinates of the view, e.g. to show the prompts there.
/// </param>
/// <param name="Access">Why, and how the user can get access.</param>
public sealed record RestrictedImage(CanvasPlacement Canvas, ContentRegion Bounds, ContentAccess Access);
