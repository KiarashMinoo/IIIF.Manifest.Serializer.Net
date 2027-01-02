using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Validation;
using ModelContextProtocol;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Mcp;

/// <summary>A manifest or a collection, with the version that it was written in.</summary>
internal sealed class IiifDocument
{
    private readonly Collection? _collection;
    private readonly Manifest? _manifest;

    private IiifDocument(string json, JObject root)
    {
        Version = IiifPresentationVersionDetector.Detect(root);
        var type = ((root["type"] ?? root["@type"]) as JValue)?.Value as string ?? (root["sequences"] is null ? null : "Manifest");
        switch (type)
        {
            case "Manifest" or "sc:Manifest":
                _manifest = IiifSerializer.DeserializeManifest(json);
                break;
            case "Collection" or "sc:Collection":
                _collection = IiifSerializer.DeserializeCollection(json);
                break;
            default:
                throw new McpException($"Only manifests and collections are supported, and the type of this document is '{Text.Shorten(type ?? "missing", 100)}'.");
        }

        Type = _manifest is null ? "Collection" : "Manifest";
    }

    public string Type { get; }

    public IiifPresentationVersion Version { get; }

    public string? Id => _manifest?.Id ?? _collection?.Id;

    /// <exception cref="McpException">The text isn't a readable manifest or collection. Its message is meant for the assistant.</exception>
    public static IiifDocument Parse(string json)
    {
        try
        {
            return new IiifDocument(json, ParseJson(json) as JObject ?? throw new McpException("The document isn't a JSON object."));
        }
        catch (Exception ex) when (ex is not McpException)
        {
            // The SDK reads documents from anywhere, and a strange one can fail with more than a JsonException.
            throw new McpException($"The document can't be read: {Text.Shorten(ex.Message, 500)}", ex);
        }
    }

    public static JToken ParseJson(string json)
    {
        using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
        return JToken.Load(reader);
    }

    public IiifValidationResult Validate(IiifPresentationVersion version, bool strict)
    {
        var options = new IiifValidationOptions(version, strict);
        return _manifest is null ? IiifValidator.ValidateCollection(_collection!, options) : IiifValidator.ValidateManifest(_manifest, options);
    }

    public string Write(IiifPresentationVersion version)
    {
        var options = new IiifSerializerOptions(version);
        return _manifest is null ? IiifSerializer.Serialize(_collection!, options) : IiifSerializer.Serialize(_manifest, options);
    }

    /// <summary>The document as 3.0, whatever its version, so that documents of different versions can be compared.</summary>
    public JToken Normalize()
    {
        return ParseJson(Write(IiifPresentationVersion.V3_0));
    }
}
