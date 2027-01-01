using SkiaSharp.Views.Maui.Controls.Hosting;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     Sets up an application for <see cref="IiifManifestViewer" />.
/// </summary>
public static class AppBuilderExtensions
{
    /// <summary>
    ///     Registers what <see cref="IiifManifestViewer" /> needs. Call this in <c>MauiProgram</c>. An application that
    ///     already calls <c>UseSkiaSharp</c> doesn't need it.
    /// </summary>
    public static MauiAppBuilder UseIiifViewer(this MauiAppBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.UseSkiaSharp();
    }
}
