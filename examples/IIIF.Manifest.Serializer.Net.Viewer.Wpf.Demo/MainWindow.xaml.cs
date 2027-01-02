using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using IIIF.Manifests.Serializer.Extensions;

namespace IIIF.Manifests.Serializer.Viewer.Wpf.Demo;

public partial class MainWindow
{
    // Any viewer that supports IIIF Content State. The address box of this application opens the links too.
    private const string ViewerUrl = "https://theseusviewer.org/";

    private readonly HttpClient _client = new();
    private readonly RegionSelection _selection = new();

    public MainWindow()
    {
        InitializeComponent();
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("IIIF.Manifest.Serializer.Net.Viewer.Wpf.Demo");
        Viewer.Overlays.Add(_selection);
        _selection.SelectedChanged += OnSelectedChanged;

        var model = (MainViewModel)DataContext;
        model.Opened += target =>
        {
            if (target is not null) Viewer.GoTo(target);
            _selection.Selected = target?.Region is null ? null : target;
            Viewer.Overlays[0] = _selection; // draws it again
        };
        Closed += (_, _) =>
        {
            model.Dispose();
            _client.Dispose();
        };
    }

    private void OnDrawClick(object sender, RoutedEventArgs e)
    {
        _selection.IsDrawing = Draw.IsChecked == true;
        Viewer.Cursor = _selection.IsDrawing ? Cursors.Cross : null;
    }

    private async void OnSelectedChanged(object? sender, EventArgs e)
    {
        if (_selection.Selected is not { } target || Viewer.Manifest is not { } manifest)
        {
            Share.Visibility = Visibility.Collapsed;
            return;
        }

        var link = ContentLink.Create(manifest, target).ToUrl(ViewerUrl);
        LinkText.Text = link;
        CitationText.Text = Citation.Create(manifest, target, link).ToString();
        ImageText.Text = string.Empty;
        Share.Visibility = Visibility.Visible;
        try
        {
            var urls = await RegionImage.GetUrlsAsync(manifest, target, new HttpImageInfoProvider(_client));
            if (_selection.Selected == target) ImageText.Text = urls.FirstOrDefault() ?? "The server can't cut images.";
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or Newtonsoft.Json.JsonException)
        {
            if (_selection.Selected == target) ImageText.Text = exception.Message;
        }
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText((string)((Button)sender).Tag);
    }
}
