using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using IIIF.Manifests.Serializer.Validation;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace IIIF.Manifests.Serializer.Mcp;

[JsonConverter(typeof(JsonStringEnumConverter<PresentationVersion>))]
internal enum PresentationVersion
{
    [JsonStringEnumMemberName("3.0")] V3,
    [JsonStringEnumMemberName("2.1")] V21,
    [JsonStringEnumMemberName("2.0")] V20
}

internal sealed record DocumentInfo(string Type, string? Id, string Version);

internal sealed record Finding(string Rule, string Severity, string Message, string Path);

/// <summary>Problems, the most severe ones first. NextOffset is where to go on, or null at the end.</summary>
internal sealed record ValidationAnswer(DocumentInfo Document, string CheckedAs, bool Valid, IReadOnlyDictionary<string, int> Counts, IReadOnlyList<Finding> Findings, int? NextOffset);

/// <summary>Differences. NextOffset is where to go on, or null at the end.</summary>
internal sealed record ComparisonAnswer(DocumentInfo First, DocumentInfo Second, bool Equal, IReadOnlyDictionary<string, int> Counts, IReadOnlyList<Change> Changes, int? NextOffset);

/// <summary>What converting to 2.x loses, found by reading the result again.</summary>
internal sealed record Losses(int Count, IReadOnlyList<Change> Examples);

/// <summary>What comes before the JSON. Length is that of the whole JSON, and NextOffset is where its next part starts, or null if this is the last one.</summary>
internal sealed record ConversionAnswer(DocumentInfo Document, string ConvertedTo, int Length, int Offset, int? NextOffset, Losses? Losses);

internal sealed record SaveAnswer(DocumentInfo Document, string ConvertedTo, string SavedAs, Losses? Losses);

/// <summary>The tools of the server. Answers have a limited size, because they take up the assistant's context.</summary>
internal sealed class ManifestTools(DocumentSource documents)
{
    /// <summary>Characters in an answer, roughly 6,000 tokens. Assistants warn about or refuse much longer ones.</summary>
    internal const int MaxAnswer = 20_000;

    private const int MaxExamples = 20;

    private const string SourceDescription = "An http(s) address, the JSON itself, or the name of a .json file if the user shared a folder.";

    internal static JsonSerializerOptions JsonOptions { get; } = new(McpJsonUtilities.DefaultOptions)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // Otherwise every letter of a Persian or Chinese label takes six characters.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static IEnumerable<McpServerTool> Create(DocumentSource documents, ServerOptions options)
    {
        var tools = new ManifestTools(documents);
        var createOptions = new McpServerToolCreateOptions { SerializerOptions = JsonOptions };

        yield return McpServerTool.Create(tools.ValidateAsync, createOptions);
        yield return McpServerTool.Create(tools.CompareAsync, createOptions);
        yield return McpServerTool.Create(tools.ConvertAsync, createOptions);
        if (options.Folder is not null) yield return McpServerTool.Create(tools.ConvertToFileAsync, createOptions);
    }

    [McpServerTool(Name = "validate_manifest", Title = "Validate a IIIF manifest", ReadOnly = true, OpenWorld = true)]
    [Description("Checks a IIIF Presentation API 2.x or 3.0 manifest or collection, and lists problems with their severity and place in the 3.0 form. " +
                 "It checks the most important rules, not the complete specification.")]
    public async Task<ValidationAnswer> ValidateAsync(
        [Description(SourceDescription)] string source,
        [Description("The version to check for. With 2.1 or 2.0, a manifest is also checked for 3.0 properties that converting would lose.")]
        PresentationVersion version = PresentationVersion.V3,
        [Description("Also report recommendations, not only requirements.")]
        bool strict = false,
        [Description("The nextOffset of the previous answer, to go on.")]
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        var document = await LoadAsync(source, offset > 0, cancellationToken);
        var result = document.Validate(ToSdk(version), strict);
        var findings = result.Errors.OrderByDescending(x => x.Severity)
            .Select(x => new Finding(x.RuleId, Name(x.Severity), Text.Shorten(x.Message, 500), x.Path))
            .ToList();
        var (page, nextOffset) = Page(findings, offset);
        return new ValidationAnswer(Info(document), Name(version), result.IsValid, Count(findings, x => x.Severity), page, nextOffset);
    }

    [McpServerTool(Name = "compare_manifests", Title = "Compare two IIIF manifests", ReadOnly = true, OpenWorld = true)]
    [Description("Lists what differs between two IIIF manifests or collections. They can have different versions, since both are compared in their 3.0 form. " +
                 "Resources are matched by id, and metadata by label. Different ids of annotation pages aren't listed. Long values are shortened.")]
    public async Task<ComparisonAnswer> CompareAsync(
        [Description(SourceDescription)] string first,
        [Description(SourceDescription)] string second,
        [Description("The nextOffset of the previous answer, to go on.")]
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        var a = await LoadAsync(first, offset > 0, cancellationToken);
        var b = await LoadAsync(second, offset > 0, cancellationToken);
        var changes = DocumentComparer.Compare(a.Normalize(), b.Normalize());
        var (page, nextOffset) = Page(changes, offset);
        return new ComparisonAnswer(Info(a), Info(b), changes.Count == 0, Count(changes, x => x.Kind), page, nextOffset);
    }

    [McpServerTool(Name = "convert_manifest", Title = "Convert a IIIF manifest", ReadOnly = true, OpenWorld = true)]
    [Description("Converts a IIIF manifest or collection to another version of the Presentation API. Answers with a summary, which for 2.x also lists what was lost, " +
                 "and then the JSON. 3.0 properties that are still in the 2.x JSON aren't listed, although other software may ignore them. Long JSON comes in parts to be joined without anything in between; get the next one with nextOffset.")]
    public async Task<IEnumerable<ContentBlock>> ConvertAsync(
        [Description(SourceDescription)] string source,
        [Description("The version to convert to.")]
        PresentationVersion version = PresentationVersion.V3,
        [Description("The nextOffset of the previous answer, to get the next part.")]
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        var document = await LoadAsync(source, offset > 0, cancellationToken);
        var converted = document.Write(ToSdk(version));
        var json = IiifDocument.ParseJson(converted).ToString(Newtonsoft.Json.Formatting.None);
        CheckOffset(offset, json.Length);

        var end = Text.SafeCut(json, Math.Min(json.Length, offset + MaxAnswer));
        var answer = new ConversionAnswer(Info(document), Name(version), json.Length, offset, end < json.Length ? end : null,
            offset == 0 ? FindLosses(document, converted, version) : null);
        return
        [
            new TextContentBlock { Text = JsonSerializer.Serialize(answer, JsonOptions) },
            new TextContentBlock { Text = json[offset..end] }
        ];
    }

    [McpServerTool(Name = "convert_manifest_to_file", Title = "Convert a IIIF manifest and save it", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("Converts a IIIF manifest or collection like convert_manifest, and saves the JSON as a new file in the folder that the user shared. " +
                 "Better for long documents. Existing files aren't replaced.")]
    public async Task<SaveAnswer> ConvertToFileAsync(
        [Description(SourceDescription)] string source,
        [Description("The name of the new file, ending in .json. Folders in it have to exist.")]
        string fileName,
        [Description("The version to convert to.")]
        PresentationVersion version = PresentationVersion.V3,
        CancellationToken cancellationToken = default)
    {
        var document = await LoadAsync(source, false, cancellationToken);
        var converted = document.Write(ToSdk(version));
        await documents.SaveAsync(fileName, converted, cancellationToken);
        return new SaveAnswer(Info(document), Name(version), fileName, FindLosses(document, converted, version));
    }

    private async Task<IiifDocument> LoadAsync(string source, bool reuse, CancellationToken cancellationToken)
    {
        return IiifDocument.Parse(await documents.LoadAsync(source, reuse, cancellationToken));
    }

    private static Losses? FindLosses(IiifDocument document, string converted, PresentationVersion version)
    {
        if (version == PresentationVersion.V3) return null;

        var changes = DocumentComparer.Compare(document.Normalize(), IiifDocument.Parse(converted).Normalize());
        return new Losses(changes.Count, [.. changes.Take(MaxExamples)]);
    }

    private static (IReadOnlyList<T> Items, int? NextOffset) Page<T>(IReadOnlyList<T> items, int offset)
    {
        CheckOffset(offset, items.Count);

        var length = 0;
        var end = offset;
        while (end < items.Count)
        {
            length += JsonSerializer.Serialize(items[end], JsonOptions).Length;
            if (length > MaxAnswer && end > offset) break;
            end++;
        }

        return ([.. items.Skip(offset).Take(end - offset)], end < items.Count ? end : null);
    }

    private static void CheckOffset(int offset, int count)
    {
        if (offset < 0 || offset > count) throw new McpException($"The offset has to be between 0 and {count}.");
    }

    private static Dictionary<string, int> Count<T>(IEnumerable<T> items, Func<T, string> key)
    {
        return items.CountBy(key).ToDictionary();
    }

    private static DocumentInfo Info(IiifDocument document)
    {
        return new DocumentInfo(document.Type, document.Id is null ? null : Text.Shorten(document.Id, 500), document.Version switch
        {
            IiifPresentationVersion.V3_0 => "3.0",
            // 2.0 and 2.1 have the same context, so they can't be told apart.
            _ => "2.x"
        });
    }

    private static string Name(IiifValidationSeverity severity)
    {
        return severity.ToString().ToLowerInvariant();
    }

    private static string Name(PresentationVersion version)
    {
        return version switch { PresentationVersion.V20 => "2.0", PresentationVersion.V21 => "2.1", _ => "3.0" };
    }

    private static IiifPresentationVersion ToSdk(PresentationVersion version)
    {
        return version switch
        {
            PresentationVersion.V20 => IiifPresentationVersion.V2_0,
            PresentationVersion.V21 => IiifPresentationVersion.V2_1,
            _ => IiifPresentationVersion.V3_0
        };
    }
}
