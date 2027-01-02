using System.Text.Json.Nodes;

namespace IIIF.Manifests.Serializer.ImageServer;

/// <summary>Writes the <c>info.json</c> that tells viewers what they can request.</summary>
internal static class ImageInfoDocument
{
    public static string Create(ImageApiVersion version, string id, ImageSize image, ImageServerOptions options)
    {
        var scaleFactors = new List<int> { 1 };
        while (!FitsInto(image.ReducedBy(scaleFactors[^1]), options.TileSize)) scaleFactors.Add(scaleFactors[^1] * 2);

        // The same reductions as for the tiles, so that the server can use its decoded images for both.
        var sizes = scaleFactors.Skip(1).Reverse().Select(image.ReducedBy).Where(x => FitsInto(x, options.MaxSideLength));

        var document = new JsonObject { ["@context"] = $"http://iiif.io/api/image/{(int)version}/context.json" };
        if (version == ImageApiVersion.V3)
        {
            document["id"] = id;
            document["type"] = "ImageService3";
            document["protocol"] = "http://iiif.io/api/image";
            document["profile"] = "level2";
            document["maxWidth"] = options.MaxSideLength;
            document["extraFormats"] = new JsonArray("webp");
            document["extraQualities"] = new JsonArray("color", "gray", "bitonal");
            document["extraFeatures"] = new JsonArray("mirroring", "sizeUpscaling");
        }
        else
        {
            document["@id"] = id;
            document["protocol"] = "http://iiif.io/api/image";
            document["profile"] = new JsonArray("http://iiif.io/api/image/2/level2.json", new JsonObject
            {
                ["formats"] = new JsonArray("webp"),
                ["maxWidth"] = options.MaxSideLength,
                ["supports"] = new JsonArray("mirroring", "regionSquare")
            });
        }

        document["width"] = image.Width;
        document["height"] = image.Height;
        document["sizes"] = new JsonArray(sizes.Select(x => (JsonNode)new JsonObject { ["width"] = x.Width, ["height"] = x.Height }).ToArray());
        document["tiles"] = new JsonArray(new JsonObject
        {
            ["width"] = options.TileSize,
            ["scaleFactors"] = new JsonArray(scaleFactors.Select(x => (JsonNode)x).ToArray())
        });
        return document.ToJsonString();
    }

    private static bool FitsInto(ImageSize size, int sideLength)
    {
        return size.Width <= sideLength && size.Height <= sideLength;
    }
}
