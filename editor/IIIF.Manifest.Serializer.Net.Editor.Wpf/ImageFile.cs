namespace IIIF.Manifests.Serializer.Editor.Wpf;

/// <summary>An image that the user has picked.</summary>
/// <param name="Name">The name of the file, without its folder.</param>
/// <param name="Data">Its content.</param>
public sealed record ImageFile(string Name, byte[] Data);
