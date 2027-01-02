using Microsoft.Extensions.FileProviders;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.ImageServer;

/// <summary>An image file, and what its first bytes tell about it.</summary>
/// <param name="File">The file.</param>
/// <param name="Version">Identifies the file and its content, so that nothing old is used after it was replaced.</param>
/// <param name="EncodedSize">Size of the pixels in the file.</param>
/// <param name="Format">Format of the file, whatever its name says.</param>
/// <param name="Origin">How the pixels have to be turned.</param>
internal sealed record SourceImage(IFileInfo File, string Version, ImageSize EncodedSize, SKEncodedImageFormat Format, SKEncodedOrigin Origin)
{
    /// <summary>Size as people see the image.</summary>
    public ImageSize Size { get; } = Origin >= SKEncodedOrigin.LeftTop ? new ImageSize(EncodedSize.Height, EncodedSize.Width) : EncodedSize;
}
