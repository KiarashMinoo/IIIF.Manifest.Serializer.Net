using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.Services;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     An image that isn't in the document yet. Get it from an image service with <see cref="ImageProbe" />, or from a file with
///     <see cref="FromFile" />. Then add it as a new canvas or to an existing one.
/// </summary>
public sealed class NewImage
{
    // Differences in the shape of up to 1 % come from rounding, and aren't worth a border.
    private const double ShapeTolerance = 0.01;

    /// <summary>Describes an image file whose size is known.</summary>
    /// <param name="url">Where viewers can load it.</param>
    /// <param name="format">Its format.</param>
    /// <param name="width">Its width in pixels.</param>
    /// <param name="height">Its height in pixels.</param>
    public NewImage(string url, ImageFormat format, int width, int height)
    {
        if (string.IsNullOrWhiteSpace(url)) throw new ArgumentException("The image has no URL.", nameof(url));
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));

        Url = url;
        Format = format ?? throw new ArgumentNullException(nameof(format));
        Width = width;
        Height = height;
    }

    /// <summary>Where viewers can load the whole image.</summary>
    public string Url { get; }

    /// <summary>The format of the file at <see cref="Url" />.</summary>
    public ImageFormat Format { get; }

    /// <summary>The width in pixels.</summary>
    public int Width { get; }

    /// <summary>The height in pixels.</summary>
    public int Height { get; }

    /// <summary>The id of the image service; null for a plain file.</summary>
    public string? ServiceId { get; private init; }

    /// <summary>The Image API version of the service; null for a plain file.</summary>
    public ImageApiVersion? ServiceVersion { get; private init; }

    private string? ServiceProfile { get; init; }

    /// <summary>
    ///     Reads the format and size of an image file: JPEG, PNG, GIF, WebP, or TIFF. For others, use the constructor.
    /// </summary>
    /// <param name="file">The file. It isn't closed.</param>
    /// <param name="url">
    ///     Where the image will be when the document is published. The editor doesn't upload it, and a path on this computer
    ///     would be useless to everyone else.
    /// </param>
    /// <exception cref="InvalidDataException">The file is damaged or has another format.</exception>
    public static NewImage FromFile(Stream file, string url)
    {
        if (file is null) throw new ArgumentNullException(nameof(file));

        var (format, width, height) = ImageHeader.Read(file);
        return new NewImage(url, format, width, height);
    }

    /// <summary>
    ///     Creates a canvas of the size of the image, with the image on it. Add it with
    ///     <see cref="EditCommands.Insert" />, which is then one step to undo.
    /// </summary>
    /// <param name="manifest">The manifest it is for. It isn't changed.</param>
    /// <param name="label">The label, such as the page number.</param>
    /// <param name="id">The id of the canvas; by default, a new one below that of the manifest.</param>
    public Canvas CreateCanvas(Manifest manifest, Label label, string? id = null)
    {
        if (manifest is null) throw new ArgumentNullException(nameof(manifest));
        if (label is null) throw new ArgumentNullException(nameof(label));

        var canvas = new Canvas(id ?? $"{GetBaseId(manifest.Id)}/canvas/{Guid.NewGuid():N}", label, Height, Width);
        return canvas.AddAnnotation(CreateAnnotation(canvas));
    }

    /// <summary>
    ///     Creates an annotation that paints the image on a canvas: as large as possible, in the middle, and not distorted. Add it
    ///     with <see cref="EditCommands.AddAnnotation" />.
    /// </summary>
    public Annotation CreateAnnotation(Canvas canvas)
    {
        if (canvas is null) throw new ArgumentNullException(nameof(canvas));

        var resource = new ImageResource(Url, Format).SetHeight(Height).SetWidth(Width);
        if (ServiceId is not null) resource.AddService(CreateService());

        return new Annotation($"{canvas.Id}/annotation/{Guid.NewGuid():N}", resource, canvas.Id + GetFragment(canvas));
    }

    internal static NewImage FromService(Service service, ImageApiVersion version)
    {
        // "max" is optional in 2.x, but "full" isn't available for images above the limits of the service.
        var size = version == ImageApiVersion.V3 || service.MaxWidth is not null || service.MaxHeight is not null || service.MaxArea is not null ? "max" : "full";
        var id = service.Id.TrimEnd('/');
        return new NewImage($"{id}/full/{size}/0/default.jpg", ImageFormat.Jpg, service.Width!.Value, service.Height!.Value)
        {
            ServiceId = id, ServiceVersion = version, ServiceProfile = service.Profile
        };
    }

    // Only what identifies the service. Viewers read the rest from info.json, where it is up to date.
    private Service CreateService()
    {
        return ServiceVersion == ImageApiVersion.V2
            ? new Service("http://iiif.io/api/image/2/context.json", ServiceId!, ServiceProfile!).AsImageService2()
            : new Service("http://iiif.io/api/image/3/context.json", ServiceId!, ServiceProfile!);
    }

    private static string GetBaseId(string manifestId)
    {
        var id = manifestId.Split('#', '?')[0].TrimEnd('/');
        foreach (var ending in new[] { "/manifest.json", "/manifest" })
            if (id.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) return id[..^ending.Length];

        return id;
    }

    private string GetFragment(Canvas canvas)
    {
        if (canvas.Width is not > 0 || canvas.Height is not > 0) return "";

        var (canvasWidth, canvasHeight) = ((double)canvas.Width.Value, (double)canvas.Height.Value);
        var shape = Width * canvasHeight / (Height * canvasWidth);
        if (Math.Abs(shape - 1) <= ShapeTolerance) return "";

        var scale = Math.Min(canvasWidth / Width, canvasHeight / Height);
        var width = Math.Max(1, (int)Math.Round(Width * scale));
        var height = Math.Max(1, (int)Math.Round(Height * scale));
        return FormattableString.Invariant($"#xywh={(canvas.Width - width) / 2},{(canvas.Height - height) / 2},{width},{height}");
    }
}
