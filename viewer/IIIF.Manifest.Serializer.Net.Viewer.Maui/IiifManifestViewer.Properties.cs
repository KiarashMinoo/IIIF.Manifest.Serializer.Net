using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Windows.Input;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer.Skia;

namespace IIIF.Manifests.Serializer.Viewer.Maui;

public partial class IiifManifestViewer
{
    private static readonly BindablePropertyKey CanvasCountPropertyKey = BindableProperty.CreateReadOnly(
        nameof(CanvasCount), typeof(int), typeof(IiifManifestViewer), 0);

    private static readonly BindablePropertyKey RestrictedImagesPropertyKey = BindableProperty.CreateReadOnly(
        nameof(RestrictedImages), typeof(IReadOnlyList<RestrictedImage>), typeof(IiifManifestViewer), Array.Empty<RestrictedImage>(),
        propertyChanged: (b, _, _) => ((IiifManifestViewer)b).UpdateMessages());

    private static readonly BindablePropertyKey LoadErrorPropertyKey = BindableProperty.CreateReadOnly(
        nameof(LoadError), typeof(Exception), typeof(IiifManifestViewer), null, propertyChanged: (b, _, _) => ((IiifManifestViewer)b).UpdateMessages());

    /// <summary>Identifies <see cref="Manifest" />.</summary>
    public static readonly BindableProperty ManifestProperty = BindableProperty.Create(
        nameof(Manifest), typeof(Manifest), typeof(IiifManifestViewer), propertyChanged: (b, old, _) => ((IiifManifestViewer)b).OnManifestChanged((Manifest?)old));

    /// <summary>Identifies <see cref="CurrentIndex" />.</summary>
    public static readonly BindableProperty CurrentIndexProperty = BindableProperty.Create(
        nameof(CurrentIndex), typeof(int), typeof(IiifManifestViewer), -1, BindingMode.TwoWay, propertyChanged: (b, _, _) => ((IiifManifestViewer)b).OnCurrentIndexChanged());

    /// <summary>Identifies <see cref="CurrentCanvas" />.</summary>
    public static readonly BindableProperty CurrentCanvasProperty = BindableProperty.Create(
        nameof(CurrentCanvas), typeof(Canvas), typeof(IiifManifestViewer), null, BindingMode.TwoWay,
        propertyChanged: (b, _, _) => ((IiifManifestViewer)b).OnCurrentCanvasChanged());

    /// <summary>Identifies <see cref="LayoutMode" />.</summary>
    public static readonly BindableProperty LayoutModeProperty = BindableProperty.Create(
        nameof(LayoutMode), typeof(CanvasLayoutMode?), typeof(IiifManifestViewer), propertyChanged: (b, _, _) => ((IiifManifestViewer)b).OnLayoutModeChanged());

    /// <summary>Identifies <see cref="Connection" />.</summary>
    public static readonly BindableProperty ConnectionProperty = BindableProperty.Create(
        nameof(Connection), typeof(ViewerConnection), typeof(IiifManifestViewer), propertyChanged: (b, _, _) => ((IiifManifestViewer)b).OnConnectionChanged());

    /// <summary>Identifies <see cref="ShowMessages" />.</summary>
    public static readonly BindableProperty ShowMessagesProperty = BindableProperty.Create(
        nameof(ShowMessages), typeof(bool), typeof(IiifManifestViewer), true, propertyChanged: (b, _, _) => ((IiifManifestViewer)b).UpdateMessages());

    /// <summary>Identifies <see cref="Texts" />.</summary>
    public static readonly BindableProperty TextsProperty = BindableProperty.Create(
        nameof(Texts), typeof(ViewerTexts), typeof(IiifManifestViewer), new ViewerTexts(), validateValue: (_, value) => value is not null,
        propertyChanged: (b, _, _) => ((IiifManifestViewer)b).UpdateMessages());

    /// <summary>Identifies <see cref="Highlights" />.</summary>
    public static readonly BindableProperty HighlightsProperty = BindableProperty.Create(
        nameof(Highlights), typeof(IReadOnlyList<CanvasTarget>), typeof(IiifManifestViewer), Array.Empty<CanvasTarget>(),
        validateValue: (_, value) => value is not null, propertyChanged: (b, _, _) => ((IiifManifestViewer)b).Surface.InvalidateSurface());

    /// <summary>Identifies <see cref="HighlightColor" />.</summary>
    public static readonly BindableProperty HighlightColorProperty = BindableProperty.Create(
        nameof(HighlightColor), typeof(Color), typeof(IiifManifestViewer), Color.FromArgb("#0B57D0"),
        validateValue: (_, value) => value is not null, propertyChanged: (b, _, _) => ((IiifManifestViewer)b).Surface.InvalidateSurface());

    /// <summary>Identifies <see cref="MessageMargin" />.</summary>
    public static readonly BindableProperty MessageMarginProperty = BindableProperty.Create(
        nameof(MessageMargin), typeof(Thickness), typeof(IiifManifestViewer), default(Thickness),
        propertyChanged: (b, _, _) => ((IiifManifestViewer)b).UpdateMessageMargin());

    /// <summary>Identifies <see cref="CanvasCount" />.</summary>
    public static readonly BindableProperty CanvasCountProperty = CanvasCountPropertyKey.BindableProperty;

    /// <summary>Identifies <see cref="RestrictedImages" />.</summary>
    public static readonly BindableProperty RestrictedImagesProperty = RestrictedImagesPropertyKey.BindableProperty;

    /// <summary>Identifies <see cref="LoadError" />.</summary>
    public static readonly BindableProperty LoadErrorProperty = LoadErrorPropertyKey.BindableProperty;

    /// <summary>Canvases, or parts of them, that are outlined, such as a selection. Empty by default.</summary>
    public IReadOnlyList<CanvasTarget> Highlights
    {
        get => (IReadOnlyList<CanvasTarget>)GetValue(HighlightsProperty);
        set => SetValue(HighlightsProperty, value);
    }

    /// <summary>Space around the messages and sign-in buttons, e.g. to keep them clear of something that floats above the viewer.</summary>
    public Thickness MessageMargin
    {
        get => (Thickness)GetValue(MessageMarginProperty);
        set => SetValue(MessageMarginProperty, value);
    }

    /// <summary>The color of the outline around <see cref="Highlights" />.</summary>
    public Color HighlightColor
    {
        get => (Color)GetValue(HighlightColorProperty);
        set => SetValue(HighlightColorProperty, value);
    }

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

    /// <summary>Calls <see cref="GoToNext" />. Disabled on the last page.</summary>
    public ICommand NextCommand => _nextCommand;

    /// <summary>Calls <see cref="GoToPrevious" />. Disabled on the first page.</summary>
    public ICommand PreviousCommand => _previousCommand;

    /// <summary>Zooms in at the center.</summary>
    public ICommand ZoomInCommand => _zoomInCommand;

    /// <summary>Zooms out at the center.</summary>
    public ICommand ZoomOutCommand => _zoomOutCommand;

    /// <summary>Calls <see cref="FitToView" />.</summary>
    public ICommand FitToViewCommand => _fitToViewCommand;
}
