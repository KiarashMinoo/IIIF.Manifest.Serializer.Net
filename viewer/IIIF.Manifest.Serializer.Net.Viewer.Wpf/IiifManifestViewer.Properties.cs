using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer.Skia;

namespace IIIF.Manifests.Serializer.Viewer.Wpf;

public partial class IiifManifestViewer
{
    private static readonly DependencyPropertyKey CanvasCountPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(CanvasCount), typeof(int), typeof(IiifManifestViewer), new PropertyMetadata(0));

    private static readonly DependencyPropertyKey RestrictedImagesPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(RestrictedImages), typeof(IReadOnlyList<RestrictedImage>), typeof(IiifManifestViewer),
        new PropertyMetadata(Array.Empty<RestrictedImage>(), (d, _) => ((IiifManifestViewer)d).UpdateMessages()));

    private static readonly DependencyPropertyKey LoadErrorPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(LoadError), typeof(Exception), typeof(IiifManifestViewer), new PropertyMetadata(null, (d, _) => ((IiifManifestViewer)d).UpdateMessages()));

    /// <summary>Identifies <see cref="Manifest" />.</summary>
    public static readonly DependencyProperty ManifestProperty = DependencyProperty.Register(
        nameof(Manifest), typeof(Manifest), typeof(IiifManifestViewer), new PropertyMetadata(null, (d, e) => ((IiifManifestViewer)d).OnManifestChanged((Manifest?)e.OldValue)));

    /// <summary>Identifies <see cref="CurrentIndex" />.</summary>
    public static readonly DependencyProperty CurrentIndexProperty = DependencyProperty.Register(
        nameof(CurrentIndex), typeof(int), typeof(IiifManifestViewer),
        new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((IiifManifestViewer)d).OnCurrentIndexChanged()));

    /// <summary>Identifies <see cref="CurrentCanvas" />.</summary>
    public static readonly DependencyProperty CurrentCanvasProperty = DependencyProperty.Register(
        nameof(CurrentCanvas), typeof(Canvas), typeof(IiifManifestViewer),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((IiifManifestViewer)d).OnCurrentCanvasChanged()));

    /// <summary>Identifies <see cref="LayoutMode" />.</summary>
    public static readonly DependencyProperty LayoutModeProperty = DependencyProperty.Register(
        nameof(LayoutMode), typeof(CanvasLayoutMode?), typeof(IiifManifestViewer), new PropertyMetadata(null, (d, _) => ((IiifManifestViewer)d).OnLayoutModeChanged()));

    /// <summary>Identifies <see cref="Connection" />.</summary>
    public static readonly DependencyProperty ConnectionProperty = DependencyProperty.Register(
        nameof(Connection), typeof(ViewerConnection), typeof(IiifManifestViewer), new PropertyMetadata(null, (d, _) => ((IiifManifestViewer)d).OnConnectionChanged()));

    /// <summary>Identifies <see cref="ShowMessages" />.</summary>
    public static readonly DependencyProperty ShowMessagesProperty = DependencyProperty.Register(
        nameof(ShowMessages), typeof(bool), typeof(IiifManifestViewer), new PropertyMetadata(true, (d, _) => ((IiifManifestViewer)d).UpdateMessages()));

    /// <summary>Identifies <see cref="Texts" />.</summary>
    public static readonly DependencyProperty TextsProperty = DependencyProperty.Register(
        nameof(Texts), typeof(ViewerTexts), typeof(IiifManifestViewer), new PropertyMetadata(new ViewerTexts(), (d, _) => ((IiifManifestViewer)d).UpdateMessages()), x => x is not null);

    /// <summary>Identifies <see cref="Highlights" />.</summary>
    public static readonly DependencyProperty HighlightsProperty = DependencyProperty.Register(
        nameof(Highlights), typeof(IReadOnlyList<CanvasTarget>), typeof(IiifManifestViewer),
        new PropertyMetadata(Array.Empty<CanvasTarget>(), (d, _) => ((IiifManifestViewer)d).Surface.InvalidateVisual()), x => x is not null);

    /// <summary>Identifies <see cref="HighlightColor" />.</summary>
    public static readonly DependencyProperty HighlightColorProperty = DependencyProperty.Register(
        nameof(HighlightColor), typeof(Color), typeof(IiifManifestViewer),
        new PropertyMetadata(Color.FromRgb(0x0B, 0x57, 0xD0), (d, _) => ((IiifManifestViewer)d).Surface.InvalidateVisual()));

    /// <summary>Identifies <see cref="CanvasCount" />.</summary>
    public static readonly DependencyProperty CanvasCountProperty = CanvasCountPropertyKey.DependencyProperty;

    /// <summary>Identifies <see cref="RestrictedImages" />.</summary>
    public static readonly DependencyProperty RestrictedImagesProperty = RestrictedImagesPropertyKey.DependencyProperty;

    /// <summary>Identifies <see cref="LoadError" />.</summary>
    public static readonly DependencyProperty LoadErrorProperty = LoadErrorPropertyKey.DependencyProperty;

    /// <summary>
    ///     The manifest to show. It opens at <see cref="CurrentCanvas" /> or <see cref="CurrentIndex" /> if one of them
    ///     was set while there was no manifest, and otherwise where the manifest wants to start. Replacing one manifest
    ///     with another always starts there. After changes inside the manifest, call
    ///     <see cref="Refresh" />.
    /// </summary>
    public Manifest? Manifest
    {
        get => (Manifest?)GetValue(ManifestProperty);
        set => SetValue(ManifestProperty, value);
    }

    /// <summary>
    ///     Position of the current canvas in reading order, starting at 0; -1 if there is none. Binds two-way by default.
    ///     Values that don't exist in the manifest are ignored. Of two facing pages it is the one that was opened, by
    ///     default the first.
    /// </summary>
    public int CurrentIndex
    {
        get => (int)GetValue(CurrentIndexProperty);
        set => SetValue(CurrentIndexProperty, value);
    }

    /// <summary>
    ///     The current canvas, as an alternative to <see cref="CurrentIndex" />. Binds two-way by default. A canvas that
    ///     isn't part of the manifest is ignored.
    /// </summary>
    public Canvas? CurrentCanvas
    {
        get => (Canvas?)GetValue(CurrentCanvasProperty);
        set => SetValue(CurrentCanvasProperty, value);
    }

    /// <summary>Overrides how the manifest wants its canvases to be arranged; null, the default, follows the manifest.</summary>
    public CanvasLayoutMode? LayoutMode
    {
        get => (CanvasLayoutMode?)GetValue(LayoutModeProperty);
        set => SetValue(LayoutModeProperty, value);
    }

    /// <summary>
    ///     How images are loaded, and whether the user can sign in. By default, all viewers share a connection without
    ///     sign-in. The viewer doesn't dispose it.
    /// </summary>
    public ViewerConnection? Connection
    {
        get => (ViewerConnection?)GetValue(ConnectionProperty);
        set => SetValue(ConnectionProperty, value);
    }

    /// <summary>
    ///     Whether the viewer shows a bar with sign-in buttons and errors when needed. Set this to false to build your
    ///     own from <see cref="RestrictedImages" /> and <see cref="LoadError" />.
    /// </summary>
    public bool ShowMessages
    {
        get => (bool)GetValue(ShowMessagesProperty);
        set => SetValue(ShowMessagesProperty, value);
    }

    /// <summary>The viewer's own texts, for translating them.</summary>
    public ViewerTexts Texts
    {
        get => (ViewerTexts)GetValue(TextsProperty);
        set => SetValue(TextsProperty, value);
    }

    /// <summary>What to outline, e.g. the selection of an editor. Targets on canvases that aren't on display are ignored.</summary>
    public IReadOnlyList<CanvasTarget> Highlights
    {
        get => (IReadOnlyList<CanvasTarget>)GetValue(HighlightsProperty);
        set => SetValue(HighlightsProperty, value);
    }

    /// <summary>The color of the outline around <see cref="Highlights" />.</summary>
    public Color HighlightColor
    {
        get => (Color)GetValue(HighlightColorProperty);
        set => SetValue(HighlightColorProperty, value);
    }

    /// <summary>
    ///     What is drawn above the images and <see cref="Highlights" />, in this order, e.g. the scale bar of an extension
    ///     package. Empty by default. If an overlay changes its looks, add it again or wait until the view moves.
    /// </summary>
    public ObservableCollection<IViewerOverlay> Overlays { get; } = [];

    /// <summary>
    ///     Image files that the viewer shows instead of downloading them, by URL, e.g. because they aren't published yet.
    ///     Only for plain files, not for image services. Add a file before the canvas with it is shown.
    /// </summary>
    public IDictionary<string, byte[]> LocalImages { get; } = new ConcurrentDictionary<string, byte[]>();

    /// <summary>Number of canvases in <see cref="Manifest" />.</summary>
    public int CanvasCount => (int)GetValue(CanvasCountProperty);

    /// <summary>
    ///     The images on display that the user can't see, or only in a lesser version. Pass one of their prompts to
    ///     <see cref="ContentAuthenticator.SignInAsync" /> of the <see cref="Connection" />'s authenticator.
    /// </summary>
    public IReadOnlyList<RestrictedImage> RestrictedImages => (IReadOnlyList<RestrictedImage>)GetValue(RestrictedImagesProperty);

    /// <summary>
    ///     The latest error while loading the current canvases or their tiles; null if there was none. See
    ///     <see cref="Retry" />.
    /// </summary>
    public Exception? LoadError => (Exception?)GetValue(LoadErrorProperty);
}
