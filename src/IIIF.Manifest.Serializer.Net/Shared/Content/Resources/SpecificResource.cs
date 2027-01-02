using IIIF.Manifests.Serializer.Attributes;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Shared.Selectors;
using IIIF.Manifests.Serializer.Shared.Trackable.Objects;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Shared.Content.Resources;

/// <summary>
///     A W3C "SpecificResource" used as an <see cref="Nodes.Contents.Annotation.Annotation" />'s
///     <c>body</c> - wraps another resource (<see cref="Source" />, dispatched polymorphically via
///     <see cref="BaseResourceJsonConverter" />, e.g. an <c>ImageResource</c>) together with a
///     <see cref="Selector" /> that crops/selects part of it (cookbook recipe 0299-region: an
///     <c>ImageApiSelector</c> cropping an embedded Image resource). Distinct from
///     <see cref="Nodes.Contents.Annotation.AnnotationTarget" />, which wraps a plain resource
///     *reference* (id/type/partOf) rather than a full embeddable resource.
/// </summary>
[PresentationAPI("3.0")]
public sealed class SpecificResource : TrackableObject<SpecificResource>, IBaseResource
{
    public const string IdJName = "id";
    public const string TypeJName = "type";
    public const string SourceJName = "source";
    public const string SelectorJName = "selector";
    public const string StyleClassJName = "styleClass";

    /// <summary>
    ///     Parameterless constructor for materialization by EF Core (or other reflection-based ORMs) - not for
    ///     application code, which should always go through the other constructor overloads.
    /// </summary>
    private SpecificResource()
    {
    }

    [JsonConstructor]
    public SpecificResource(IBaseResource source)
    {
        Type = "SpecificResource";
        Source = source;
    }

    [JsonProperty(IdJName)]
    public string? Id
    {
        get => GetElementValue(x => x.Id);
        private set => SetElementValue(value);
    }

    [JsonProperty(TypeJName)]
    public string Type
    {
        get => GetElementValue(x => x.Type) ?? "SpecificResource";
        private set => SetElementValue(value);
    }

    [JsonProperty(SourceJName)]
    public IBaseResource Source
    {
        get => GetElementValue(x => x.Source)!;
        private set => SetElementValue(value);
    }

    /// <summary>The first (and typically only) selector. <see cref="Selectors" /> has all of them.</summary>
    [JsonIgnore]
    public ISelector? Selector
    {
        get => GetElementValue(x => x.Selector);
        private set => SetElementValue(value);
    }

    /// <summary>
    ///     All selectors. The W3C Annotation Model allows several that describe the same part in different ways, such as a
    ///     rectangle and an exact outline, so that a client can use the one it understands. The first one is stored in
    ///     <see cref="Selector" />, so that change tracking keeps reporting it under that name.
    /// </summary>
    [JsonProperty(SelectorJName)]
    [JsonConverter(typeof(ObjectArrayJsonConverter))]
    public IReadOnlyCollection<ISelector> Selectors
    {
        get => Selector is { } first ? [first, .. FurtherSelectors] : [];
        private set
        {
            if (value.FirstOrDefault() is { } first) Selector = first;
            if (value.Count > 1 || FurtherSelectors.Count > 0) FurtherSelectors = [.. value.Skip(1)];
        }
    }

    [JsonIgnore]
    private IReadOnlyCollection<ISelector> FurtherSelectors
    {
        get => GetElementValue(x => x.FurtherSelectors) ?? [];
        set => SetElementValue(value);
    }

    /// <summary>
    ///     Unofficial community convention (see cookbook recipe 0045-css) for associating a CSS class
    ///     with this wrapper.
    /// </summary>
    [JsonProperty(StyleClassJName)]
    public string? StyleClass
    {
        get => GetElementValue(x => x.StyleClass);
        private set => SetElementValue(value);
    }

    ResourceType? IBaseResource.Type => new(Type);

    public SpecificResource SetId(string id)
    {
        Id = id;
        return this;
    }

    /// <summary>Replaces all selectors with this one. Use <see cref="AddSelector" /> for a second one.</summary>
    public SpecificResource SetSelector(ISelector selector)
    {
        Selectors = [selector];
        return this;
    }

    /// <summary>Adds a selector that describes the same part in another way.</summary>
    public SpecificResource AddSelector(ISelector selector)
    {
        Selectors = [.. Selectors, selector];
        return this;
    }

    public SpecificResource SetStyleClass(string styleClass)
    {
        StyleClass = styleClass;
        return this;
    }
}