using IIIF.Manifests.Serializer;
using IIIF.Manifests.Serializer.ImageServer;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.Services;

// Serves the images of a folder, and a manifest that shows them as the pages of a book:
// dotnet run --project examples/IIIF.Manifest.Serializer.Net.ImageServer.Demo -- C:\images
if (args is not [var folder, ..] || !Directory.Exists(folder))
{
    Console.Error.WriteLine("Give the path of a folder with images.");
    return 1;
}

var builder = WebApplication.CreateBuilder(args[1..]);
builder.Services.AddIiifImageServer(options => options.Folder = Path.GetFullPath(folder));

var app = builder.Build();
app.MapIiifImages("/iiif");

app.MapGet("/manifest.json", (HttpContext context, IiifImageServer images) =>
{
    var root = $"{context.Request.Scheme}://{context.Request.Host}";
    var manifest = new Manifest($"{root}/manifest.json", new Label(new DirectoryInfo(folder).Name));
    foreach (var name in Directory.EnumerateFiles(folder).Select(x => Path.GetFileName(x)).Order())
    {
        // Other files than images have no size.
        if (images.GetSize(name) is not { } size) continue;

        var imageId = $"{root}/iiif/3/{Uri.EscapeDataString(name)}";
        var canvasId = $"{root}/canvas/{Uri.EscapeDataString(name)}";
        var image = new ImageResource($"{imageId}/full/max/0/default.jpg", "image/jpeg")
            .SetWidth(size.Width)
            .SetHeight(size.Height)
            .AddService(new Service("http://iiif.io/api/image/3/context.json", imageId, "level2"));
        manifest.AddItem(new Canvas(canvasId, new Label(name), size.Height, size.Width)
            .AddAnnotation(new Annotation($"{canvasId}/image", image, canvasId)));
    }

    // Viewers on other websites may load it, like the images.
    context.Response.Headers.AccessControlAllowOrigin = "*";
    return Results.Text(IiifSerializer.Serialize(manifest), "application/json");
});

app.MapGet("/", () => Results.Redirect("/manifest.json"));
app.Run();
return 0;
