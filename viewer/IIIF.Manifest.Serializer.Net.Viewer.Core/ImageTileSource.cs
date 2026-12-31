using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.Services;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Everything a viewer needs to request one IIIF image: its pyramid levels and tile URLs, or, when the
///     service can't deliver tiles, the whole-image renditions to scale instead. Immutable, and doesn't
///     fetch or draw anything itself.
/// </summary>
public sealed class ImageTileSource
{
    // Absorbs floating-point noise so that a scale of exactly 1/n selects the level with scale factor n.
    private const double ScaleTolerance = 1e-9;

    private readonly ImageRequestUrlBuilder _urls;
    private readonly bool _requestTilesByWidthOnly;

    private ImageTileSource(Service service, PixelSize size, TileSourceOptions options)
    {
        Id = service.Id;
        Size = size;
        var version = ImageServiceDescriptor.GetVersion(service);
        Version = version;
        ComplianceLevel = ImageServiceDescriptor.GetComplianceLevel(service);
        _urls = new ImageRequestUrlBuilder(Id, version, size, options);

        var levels = ReadDeclaredLevels(service, size);
        if (levels.Count == 0 && CanCutArbitraryTiles(service))
        {
            levels = CreateFallbackLevels(service, size, options.FallbackTileSize);
            // 3.0 level 1 guarantees "w,h" only for sizes the service lists itself, and these tiles aren't listed.
            _requestTilesByWidthOnly = ComplianceLevel < ImageApiComplianceLevel.Level2
                                       && !ImageServiceDescriptor.Supports(service, ImageFeature.SizeByWh);
        }

        Levels = levels.AsReadOnly();
        Renditions = CreateRenditions(service).AsReadOnly();
    }

    private ImageTileSource(string url, PixelSize size)
    {
        Id = url;
        Size = size;
        _urls = null!; // builds tile and service URLs, of which a plain file has none
        Levels = [];
        Renditions = Array.AsReadOnly([new ImageRendition(size, url)]);
    }

    /// <summary>Base URI of the image service, or the URL of a plain image file.</summary>
    public string Id { get; }

    /// <summary>Full-resolution size of the image.</summary>
    public PixelSize Size { get; }

    /// <summary>Image API version the URLs are written for; null for a plain image file.</summary>
    public ImageApiVersion? Version { get; }

    /// <summary>Compliance level the service advertises; level 0 when the profile isn't recognized, null for a plain image file.</summary>
    public ImageApiComplianceLevel? ComplianceLevel { get; }

    /// <summary>
    ///     Whether the image can be requested as tiles. This doesn't follow from
    ///     <see cref="ComplianceLevel" />: level 0 services may offer pre-generated tiles.
    /// </summary>
    public bool IsTiled => Levels.Count > 0;

    /// <summary>Pyramid levels from full resolution to the smallest; empty when not tiled.</summary>
    public IReadOnlyList<PyramidLevel> Levels { get; }

    /// <summary>
    ///     Whole-image renditions from smallest to largest. For an image that isn't tiled there is always at
    ///     least one, and showing them in order gives progressive loading. For a tiled image these are the
    ///     sizes the service lists, useful as a placeholder while tiles load, and there may be none.
    /// </summary>
    public IReadOnlyList<ImageRendition> Renditions { get; }

    /// <summary>
    ///     Creates a tile source from a service descriptor that already carries the image's dimensions.
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     The descriptor has no id or no usable width and height. Embedded services often omit the
    ///     dimensions; use <see cref="TileSourceResolver" /> to complete them from <c>info.json</c>.
    /// </exception>
    /// <exception cref="NotSupportedException">The service uses Image API 1.x.</exception>
    public static ImageTileSource FromService(Service service, TileSourceOptions? options = null)
    {
        if (service is null) throw new ArgumentNullException(nameof(service));

        options ??= new TileSourceOptions();
        if (options.FallbackTileSize <= 0) throw new ArgumentOutOfRangeException(nameof(options), "FallbackTileSize must be positive.");
        if (string.IsNullOrWhiteSpace(service.Id)) throw new ArgumentException("The image service has no id.", nameof(service));
        if (service.Width is not > 0 || service.Height is not > 0)
            throw new ArgumentException($"Image service '{service.Id}' has no usable width and height.", nameof(service));

        return new ImageTileSource(service, new PixelSize(service.Width.Value, service.Height.Value), options);
    }

    /// <summary>
    ///     Creates a tile source from the content of an <c>info.json</c> document.
    /// </summary>
    /// <inheritdoc cref="FromService" path="/exception" />
    public static ImageTileSource FromInfoJson(string json, TileSourceOptions? options = null)
    {
        return FromService(Service.FromInfoJson(json), options);
    }

    /// <summary>
    ///     Creates a source for a plain image file, without an Image API service. It isn't tiled and has a single
    ///     rendition: the file itself.
    /// </summary>
    /// <param name="url">URL of the image file.</param>
    /// <param name="size">
    ///     Pixel size of the image. Manifests often don't state it. An estimate doesn't distort the image, which is
    ///     always scaled to its bounds, but only affects how much memory it is expected to need.
    /// </param>
    public static ImageTileSource FromImageFile(string url, PixelSize size)
    {
        if (string.IsNullOrWhiteSpace(url)) throw new ArgumentException("The image has no URL.", nameof(url));
        if (size is not { Width: > 0, Height: > 0 }) throw new ArgumentOutOfRangeException(nameof(size), "Width and height must be positive.");

        return new ImageTileSource(url, size);
    }

    /// <summary>
    ///     Picks the smallest level that still has at least one image pixel per screen pixel, or full
    ///     resolution when zoomed in further than that.
    /// </summary>
    /// <param name="scale">Screen pixels per full-resolution image pixel, e.g. 0.25 when zoomed out to a quarter.</param>
    /// <exception cref="InvalidOperationException">The image isn't tiled.</exception>
    public PyramidLevel SelectLevel(double scale)
    {
        EnsureValidScale(scale);
        if (!IsTiled) throw new InvalidOperationException($"Image '{Id}' isn't tiled; use {nameof(SelectRendition)} instead.");

        return Levels.LastOrDefault(x => x.ScaleFactor * scale <= 1 + ScaleTolerance) ?? Levels[0];
    }

    /// <summary>
    ///     Picks the smallest rendition that still has at least one image pixel per screen pixel, or the
    ///     largest one available. Returns null only for a tiled image whose service lists no sizes.
    /// </summary>
    /// <param name="scale">Screen pixels per full-resolution image pixel.</param>
    public ImageRendition? SelectRendition(double scale)
    {
        EnsureValidScale(scale);
        return Renditions.FirstOrDefault(x => x.Size.Width >= Size.Width * scale * (1 - ScaleTolerance)) ?? Renditions.LastOrDefault();
    }

    /// <summary>
    ///     Computes one tile, following the tile calculation in the Image API implementation notes.
    /// </summary>
    public ImageTile GetTile(PyramidLevel level, int column, int row)
    {
        EnsureOwnLevel(level);
        if (column < 0 || column >= level.Columns) throw new ArgumentOutOfRangeException(nameof(column));
        if (row < 0 || row >= level.Rows) throw new ArgumentOutOfRangeException(nameof(row));

        return CreateTile(level, column, row);
    }

    /// <summary>
    ///     Computes the tiles of a level that intersect a viewport, row by row. The sequence is lazy.
    /// </summary>
    /// <param name="level">One of <see cref="Levels" />.</param>
    /// <param name="viewport">Visible area in full-resolution image pixels; may extend beyond the image.</param>
    public IEnumerable<ImageTile> GetTiles(PyramidLevel level, PixelRegion viewport)
    {
        EnsureOwnLevel(level);

        var left = Math.Max(0L, viewport.X);
        var top = Math.Max(0L, viewport.Y);
        var right = Math.Min(Size.Width, (long)viewport.X + viewport.Width);
        var bottom = Math.Min(Size.Height, (long)viewport.Y + viewport.Height);
        if (left >= right || top >= bottom) return [];

        var tileWidth = (long)level.TileSize.Width * level.ScaleFactor;
        var tileHeight = (long)level.TileSize.Height * level.ScaleFactor;
        var firstColumn = (int)(left / tileWidth);
        var lastColumn = (int)((right - 1) / tileWidth);
        var firstRow = (int)(top / tileHeight);
        var lastRow = (int)((bottom - 1) / tileHeight);

        return from row in Enumerable.Range(firstRow, lastRow - firstRow + 1)
            from column in Enumerable.Range(firstColumn, lastColumn - firstColumn + 1)
            select CreateTile(level, column, row);
    }

    private ImageTile CreateTile(PyramidLevel level, int column, int row)
    {
        var scaleFactor = level.ScaleFactor;
        var x = (long)column * level.TileSize.Width * scaleFactor;
        var y = (long)row * level.TileSize.Height * scaleFactor;
        var region = new PixelRegion(
            (int)x,
            (int)y,
            (int)Math.Min((long)level.TileSize.Width * scaleFactor, Size.Width - x),
            (int)Math.Min((long)level.TileSize.Height * scaleFactor, Size.Height - y));
        var size = new PixelSize(PyramidLevel.CeilingDivide(region.Width, scaleFactor), PyramidLevel.CeilingDivide(region.Height, scaleFactor));

        return new ImageTile(new TileKey(scaleFactor, column, row), region, size, _urls.Build(region, size, _requestTilesByWidthOnly));
    }

    private static List<PyramidLevel> ReadDeclaredLevels(Service service, PixelSize size)
    {
        // A scale factor should appear only once across all tile descriptions; the first one wins otherwise.
        return (from tile in service.Tiles
            where tile.Width > 0 && (tile.Height ?? tile.Width) > 0
            let tileSize = new PixelSize(tile.Width!.Value, tile.Height ?? tile.Width!.Value)
            from scaleFactor in tile.ScaleFactors
            where scaleFactor > 0
            group tileSize by scaleFactor
            into sizes
            orderby sizes.Key
            select new PyramidLevel(size, sizes.First(), sizes.Key)).ToList();
    }

    private bool CanCutArbitraryTiles(Service service)
    {
        return ComplianceLevel >= ImageApiComplianceLevel.Level1
               || (ImageServiceDescriptor.Supports(service, ImageFeature.RegionByPx)
                   && ImageServiceDescriptor.Supports(service, Version == ImageApiVersion.V2 ? ImageFeature.SizeByW : ImageFeature.SizeByWh));
    }

    private static List<PyramidLevel> CreateFallbackLevels(Service service, PixelSize size, int tileLength)
    {
        var maxWidth = service.MaxWidth ?? int.MaxValue;
        tileLength = Math.Min(tileLength, Math.Min(maxWidth, service.MaxHeight ?? maxWidth));
        if (service.MaxArea is { } maxArea) tileLength = (int)Math.Min(tileLength, Math.Floor(Math.Sqrt(maxArea)));
        if (tileLength <= 0) return [];

        var tileSize = new PixelSize(tileLength, tileLength);
        var levels = new List<PyramidLevel> { new(size, tileSize, 1) };
        while (levels[^1].Columns > 1 || levels[^1].Rows > 1) levels.Add(new PyramidLevel(size, tileSize, levels[^1].ScaleFactor * 2));

        return levels;
    }

    private List<ImageRendition> CreateRenditions(Service service)
    {
        var wholeImage = new PixelRegion(0, 0, Size.Width, Size.Height);
        var largest = GetLargestSize(service);

        // Sizes above full resolution would need 3.0's upscaling syntax.
        var renditions = service.Sizes
            .Select(x => new PixelSize(x.Width, x.Height))
            .Where(x => x.Width > 0 && x.Height > 0 && x.Width <= Size.Width && x.Height <= Size.Height)
            .Distinct()
            .OrderBy(x => (long)x.Width * x.Height)
            .Select(x => new ImageRendition(x, _urls.Build(wholeImage, x)))
            .ToList();

        if (IsTiled || (renditions.Count > 0 && renditions[^1].Size.Width >= largest.Width)) return renditions;

        // "max" is mandatory in 3.0. In 2.x it's optional and "full" is mandatory, but "full" is only
        // available when no limit makes it smaller than the image.
        if (Version == ImageApiVersion.V3 || largest != Size)
        {
            if (Version == ImageApiVersion.V3 || renditions.Count == 0) renditions.Add(new ImageRendition(largest, _urls.BuildLargest("max")));
        }
        else
        {
            renditions.Add(new ImageRendition(largest, _urls.BuildLargest("full")));
        }

        return renditions;
    }

    // "Maximum size calculation" from the Image API 3.0 implementation notes.
    private PixelSize GetLargestSize(Service service)
    {
        double width = Size.Width;
        double height = Size.Height;

        if (service.MaxArea is > 0 and var maxArea && maxArea < width * height)
        {
            var scale = Math.Sqrt(maxArea / (width * height));
            width = Math.Floor(width * scale);
            height = Math.Floor(height * scale);
        }

        if (service.MaxWidth is > 0 and var maxWidth)
        {
            var maxHeight = service.MaxHeight is > 0 ? service.MaxHeight.Value : maxWidth;
            if (maxWidth < width)
            {
                width = maxWidth;
                height = Math.Floor((double)Size.Height * maxWidth / Size.Width + 0.5);
            }

            if (maxHeight < height)
            {
                height = maxHeight;
                width = Math.Floor((double)Size.Width * maxHeight / Size.Height + 0.5);
            }
        }

        return new PixelSize(Math.Max(1, (int)width), Math.Max(1, (int)height));
    }

    private void EnsureOwnLevel(PyramidLevel level)
    {
        if (level is null) throw new ArgumentNullException(nameof(level));
        if (!Levels.Contains(level)) throw new ArgumentException($"The level doesn't belong to image '{Id}'.", nameof(level));
    }

    private static void EnsureValidScale(double scale)
    {
        if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale), "Scale must be positive and finite.");
    }
}
