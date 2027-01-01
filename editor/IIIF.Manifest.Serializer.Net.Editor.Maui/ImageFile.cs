namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>An image that the user has picked on the device.</summary>
/// <param name="Name">The name of the file, without its folder.</param>
/// <param name="Data">Its content.</param>
public sealed record ImageFile(string Name, byte[] Data);
