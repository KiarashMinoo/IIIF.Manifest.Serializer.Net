using System.ComponentModel.DataAnnotations.Schema;
using IIIF.Manifests.Serializer.Attributes;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.Interfaces;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.SystemTextJson;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Nodes;

/// <summary>
///     IIIF Collection resource - an ordered list of Manifests and/or Collections.
/// </summary>
[PresentationAPI("2.0", Notes = "Supported in 2.x and 3.0. Paging properties added in 2.0.")]
[System.Text.Json.Serialization.JsonConverter(typeof(CollectionSystemTextJsonConverter))]
public sealed class Collection : BaseNode<Collection>, IViewingDirectionSupport<Collection>
{
    public const string CollectionsJName = "collections";
    public const string ManifestsJName = "manifests";
    public const string MembersJName = "members";
    public const string TotalJName = "total";
    public const string FirstJName = "first";
    public const string LastJName = "last";
    public const string NextJName = "next";
    public const string PrevJName = "prev";
    public const string StartIndexJName = "startIndex";

    /// <summary>
    ///     Parameterless constructor for materialization by EF Core (or other reflection-based ORMs) - not for
    ///     application code, which should always go through the other constructor overloads.
    /// </summary>
    private Collection()
    {
    }

    [Newtonsoft.Json.JsonConstructor]
    internal Collection(string id) : base(id, "sc:Collection")
    {
    }

    public Collection(string id, Label label) : this(id)
    {
        AddLabel(label);
    }

    public Collection(string id, IReadOnlyCollection<Label> labels) : this(id)
    {
        SetLabel(labels);
    }

    /// <summary>
    ///     Legacy (2.x) view of nested Collections. Computed from
    ///     <see cref="BaseNode{TBaseNode}.Items" /> (the 3.0-native storage).
    /// </summary>
    [PresentationAPI("2.0", "2.1", IsDeprecated = true, DeprecatedInVersion = "3.0", ReplacedBy = "items")]
    [Obsolete("Deprecated in IIIF Presentation API 3.0. Use Items instead.")]
    [NotMapped]
    [JsonProperty(CollectionsJName)]
    [JsonConverter(typeof(ObjectArrayJsonConverter), true)]
    public IReadOnlyCollection<Collection> Collections
    {
        get => Items.OfType<Collection>().ToList();
        private set => ReadItems(value ?? [], false);
    }

    /// <summary>
    ///     Legacy (2.x) view of referenced Manifest ids. Computed from
    ///     <see cref="BaseNode{TBaseNode}.Items" /> — each id backs a minimal 3.0-native
    ///     <see cref="Manifest" /> stub. When reading JSON, the entries can also be objects with a label.
    /// </summary>
    [PresentationAPI("2.0", "2.1", IsDeprecated = true, DeprecatedInVersion = "3.0", ReplacedBy = "items")]
    [Obsolete("Deprecated in IIIF Presentation API 3.0. Use Items instead.")]
    [NotMapped]
    [JsonIgnore]
    public IReadOnlyCollection<string> Manifests => Items.OfType<Manifest>().Select(x => x.Id).ToList();

    [JsonProperty(ManifestsJName)]
    private IReadOnlyCollection<object> ManifestEntries
    {
        get => Items.OfType<Manifest>().Select(x => (object)(x.IsEmbedded ? x : ToReference(x))).ToList();
        set => ReadItems(value ?? [], false);
    }

    /// <summary>
    ///     Legacy (2.1) view of the ordered, mixed Manifest/Collection list — the closest 2.x
    ///     analogue to 3.0 <c>items</c>. Computed directly from <see cref="BaseNode{TBaseNode}.Items" />.
    /// </summary>
    [PresentationAPI("2.0", "2.1", IsDeprecated = true, DeprecatedInVersion = "3.0", ReplacedBy = "items")]
    [Obsolete("Deprecated in IIIF Presentation API 3.0. Use Items instead.")]
    [NotMapped]
    [JsonProperty(MembersJName)]
    public IReadOnlyCollection<object> Members
    {
        get => Items.Select(x => (object)x).ToList();
        private set => ReadItems(value ?? [], true);
    }

    [PresentationAPI("2.0")]
    [JsonProperty(TotalJName)]
    public int? Total
    {
        get => GetElementValue(x => x.Total);
        private set => SetElementValue(value);
    }

    [PresentationAPI("2.0", Notes = "Paging property")]
    [JsonProperty(FirstJName)]
    public string? First
    {
        get => GetElementValue(x => x.First);
        private set => SetElementValue(value);
    }

    [PresentationAPI("2.0", Notes = "Paging property")]
    [JsonProperty(LastJName)]
    public string? Last
    {
        get => GetElementValue(x => x.Last);
        private set => SetElementValue(value);
    }

    [PresentationAPI("2.0", Notes = "Paging property")]
    [JsonProperty(NextJName)]
    public string? Next
    {
        get => GetElementValue(x => x.Next);
        private set => SetElementValue(value);
    }

    [PresentationAPI("2.0", Notes = "Paging property")]
    [JsonProperty(PrevJName)]
    public string? Prev
    {
        get => GetElementValue(x => x.Prev);
        private set => SetElementValue(value);
    }

    [PresentationAPI("2.0", Notes = "Paging property")]
    [JsonProperty(StartIndexJName)]
    public int? StartIndex
    {
        get => GetElementValue(x => x.StartIndex);
        private set => SetElementValue(value);
    }

    [PresentationAPI("2.0")]
    [JsonProperty(Constants.ViewingDirectionJName)]
    public ViewingDirection? ViewingDirection
    {
        get => GetElementValue(x => x.ViewingDirection);
        private set => SetElementValue(value);
    }

    /// <summary>
    ///     A full Canvas to show while this Collection's own content plays or is rendered, e.g. the score for a recording. It is
    ///     3.0-only, so the generic serialization that 2.x uses ignores it.
    /// </summary>
    [PresentationAPI("3.0")]
    [JsonIgnore]
    public Canvas? AccompanyingCanvas
    {
        get => GetElementValue(x => x.AccompanyingCanvas);
        private set => SetElementValue(value);
    }

    public Collection SetViewingDirection(ViewingDirection viewingDirection)
    {
        ViewingDirection = viewingDirection;
        return this;
    }

    public Collection SetAccompanyingCanvas(Canvas accompanyingCanvas)
    {
        AccompanyingCanvas = accompanyingCanvas;
        return this;
    }

    public Collection SetTotal(int total)
    {
        Total = total;
        return this;
    }

    public Collection SetFirst(string first)
    {
        First = first;
        return this;
    }

    public Collection SetLast(string last)
    {
        Last = last;
        return this;
    }

    public Collection SetNext(string next)
    {
        Next = next;
        return this;
    }

    public Collection SetPrev(string prev)
    {
        Prev = prev;
        return this;
    }

    public Collection SetStartIndex(int startIndex)
    {
        StartIndex = startIndex;
        return this;
    }

    [PresentationAPI("2.0", "2.1", IsDeprecated = true, DeprecatedInVersion = "3.0", ReplacedBy = "items")]
    [Obsolete("Deprecated in IIIF Presentation API 3.0. Construct items directly via AddItem instead.")]
    public Collection AddCollection(Collection collection)
    {
        AddItem(collection);
        return this;
    }

    [PresentationAPI("2.0", "2.1", IsDeprecated = true, DeprecatedInVersion = "3.0", ReplacedBy = "items")]
    [Obsolete("Deprecated in IIIF Presentation API 3.0. Construct items directly via AddItem instead.")]
    public Collection RemoveCollection(Collection collection)
    {
        RemoveItem(collection);
        return this;
    }

    [PresentationAPI("2.0", "2.1", IsDeprecated = true, DeprecatedInVersion = "3.0", ReplacedBy = "items")]
    [Obsolete("Deprecated in IIIF Presentation API 3.0. Use AddManifestReference instead.")]
    public Collection AddManifest(string manifestId)
    {
        AddItem(new Manifest(manifestId));
        return this;
    }

    /// <summary>
    ///     Adds a reference to a Manifest by id — the 3.0-preferred replacement for the legacy
    ///     bare-id <c>manifests</c> array. The Manifest it adds has no label, which
    ///     2.x and 3.0 require; to give one, add a Manifest with <c>AddItem</c>.
    /// </summary>
    public Collection AddManifestReference(string manifestId)
    {
        AddItem(new Manifest(manifestId));
        return this;
    }

    [PresentationAPI("2.0", "2.1", IsDeprecated = true, DeprecatedInVersion = "3.0", ReplacedBy = "items")]
    [Obsolete("Deprecated in IIIF Presentation API 3.0. Use AddManifestReference instead.")]
    public Collection RemoveManifest(string manifestId)
    {
        var existing = Items.OfType<Manifest>().FirstOrDefault(x => x.Id == manifestId);
        if (existing is not null) RemoveItem(existing);

        return this;
    }

    [PresentationAPI("2.0", "2.1", IsDeprecated = true, DeprecatedInVersion = "3.0", ReplacedBy = "items")]
    [Obsolete("Deprecated in IIIF Presentation API 3.0. Construct items directly via AddItem instead.")]
    public Collection AddMember(object member)
    {
        switch (member)
        {
            case Manifest manifest:
                AddItem(manifest);
                break;
            case Collection collection:
                AddItem(collection);
                break;
            case string manifestId:
                AddItem(new Manifest(manifestId));
                break;
        }

        return this;
    }

    [PresentationAPI("2.0", "2.1", IsDeprecated = true, DeprecatedInVersion = "3.0", ReplacedBy = "items")]
    [Obsolete("Deprecated in IIIF Presentation API 3.0. Construct items directly via AddItem instead.")]
    public Collection RemoveMember(object member)
    {
        switch (member)
        {
            case Manifest or Collection:
                RemoveItem((IBaseItem)member);
                break;
            case string manifestId:
                RemoveManifestItem(manifestId);
                break;
        }

        return this;
    }

    // 2.x requires the label next to the id. The rest of a manifest that was built in code is only in members.
    private static Manifest ToReference(Manifest manifest)
    {
        var reference = new Manifest(manifest.Id);
        if (manifest.ElementDescriptors.TryGetValue(nameof(Label), out var label)) reference.ElementDescriptors[nameof(Label)] = label;
        return reference;
    }

    private void RemoveManifestItem(string manifestId)
    {
        var existing = Items.OfType<Manifest>().FirstOrDefault(x => x.Id == manifestId);
        if (existing is not null) RemoveItem(existing);
    }

    // A document can have collections, manifests, and members side by side, in any order, and members can repeat the others
    // with more details. So nothing that was already read is lost here, and members decides about the order.
    private void ReadItems(IEnumerable<object> entries, bool first)
    {
        var read = entries.Select(ReadEntry).OfType<IBaseItem>().ToList();
        var (preferred, others) = first ? (read, Items.ToList()) : (Items.ToList(), read);
        var known = new HashSet<string>(preferred.Select(x => x.Id));
        SetItems([.. preferred, .. others.Where(x => !known.Contains(x.Id))]);
    }

    private static IBaseItem? ReadEntry(object entry)
    {
        switch (entry)
        {
            case Collection collection:
                collection.IsEmbedded = true;
                return collection;
            case string manifestId:
                return new Manifest(manifestId);
            case JObject obj when (string?)obj[IdJName] is not null:
                var serializer = JsonSerializer.Create(JsonSerializerSettings);
                if ((string?)obj[TypeJName] is "sc:Collection" or "Collection") return ReadEntry(obj.ToObject<Collection>(serializer)!);

                var manifest = obj.ToObject<Manifest>(serializer)!;
                manifest.IsEmbedded = true;
                return manifest;
            default:
                return null;
        }
    }
}
