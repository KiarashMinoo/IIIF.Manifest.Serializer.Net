using System.Diagnostics.CodeAnalysis;
using IIIF.Manifests.Serializer.ChangeTracking;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Shared.Trackable.Core;

public partial class TrackableObject
{
    /// <summary>
    ///     Marks the key of an additional property that only 3.0 JSON may contain, so that the generic serialization, which
    ///     2.x uses, leaves it out.
    /// </summary>
    internal const string V3OnlyPrefix = "3.0:";

    [JsonIgnore] internal readonly Dictionary<string, IElementDescriptor> ElementDescriptors = [];

    protected internal static JsonSerializerSettings JsonSerializerSettings { get; } = new()
    {
        Formatting = Formatting.Indented,
        // Otherwise a text that looks like a date, e.g. in metadata, is turned into one and comes back in another format.
        DateParseHandling = DateParseHandling.None,
        NullValueHandling = NullValueHandling.Ignore,
        DefaultValueHandling = DefaultValueHandling.Ignore,
        ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
        ContractResolver = new IIIFJsonContractResolver()
    };

    /// <summary>Gives another object the values of this one, except for those of the named members.</summary>
    internal void CopyElementsTo(TrackableObject target, params string[] except)
    {
        foreach (var (name, descriptor) in ElementDescriptors.Where(x => !except.Contains(x.Key) && x.Value.ModificationType != ModificationType.Removed).ToList())
            target.ElementDescriptors[name] = new ElementDescriptor(descriptor.Value, descriptor.IsAdditional);
    }

    public string Serialize()
    {
        return JsonConvert.SerializeObject(this, JsonSerializerSettings);
    }

    public static TTrackableObject Parse<TTrackableObject>(string json)
        where TTrackableObject : TrackableObject
    {
        return !TryParse<TTrackableObject>(json, out var trackableObject)
            ? throw new ArgumentException("JSON string cannot be null or whitespace.", nameof(json))
            : trackableObject;
    }

    public static bool TryParse<TTrackableObject>(string json, [MaybeNullWhen(false)] out TTrackableObject trackableObject)
        where TTrackableObject : TrackableObject
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            trackableObject = null;
            return false;
        }

        trackableObject = JsonConvert.DeserializeObject<TTrackableObject>(json, JsonSerializerSettings);

        // Change tracking (issue #23): a document freshly loaded from storage has no "pending
        // edits" yet - establish this as the clean baseline, per docs/CHANGE_TRACKING.md's
        // "deserialization starts clean by default" decision. TTrackableObject is only constrained
        // to the non-generic TrackableObject here (Parse<T>/TryParse<T> serve every trackable type,
        // including this base class itself), so the change-tracking interface is checked at
        // runtime rather than via a compile-time generic constraint.
        (trackableObject as IIiifChangeTrackable)?.ClearChanges();

        return trackableObject is not null;
    }
}