using IIIF.Manifests.Serializer.Attributes;
using IIIF.Manifests.Serializer.Shared.Selectors;
using IIIF.Manifests.Serializer.Shared.Trackable.Objects;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Nodes.Contents.Annotation;

/// <summary>
///     An <see cref="Annotation" />'s target - the resource (and optionally a specific part of it) the
///     annotation applies to. Serializes as one of the shapes the W3C Annotation Model allows (chosen
///     automatically by <see cref="AnnotationTargetJsonConverter" />): a bare URI string, a typed
///     resource reference (optionally with a single <see cref="PartOfId" />), or a full SpecificResource
///     wrapping a <see cref="Selector" />. Implicitly convertible from <c>string</c> so every existing
///     bare-URI call site keeps compiling unchanged.
/// </summary>
[PresentationAPI("3.0")]
[JsonConverter(typeof(AnnotationTargetJsonConverter))]
public sealed class AnnotationTarget : TrackableObject<AnnotationTarget>
{
    /// <summary>
    ///     Parameterless constructor for materialization by EF Core (or other reflection-based ORMs) - not for
    ///     application code, which should always go through the other constructor overloads.
    /// </summary>
    private AnnotationTarget()
    {
    }

    public AnnotationTarget(string sourceId, string? sourceType = null)
    {
        SourceId = sourceId;
        SourceType = sourceType;
    }

    public string SourceId
    {
        get => GetElementValue(x => x.SourceId)!;
        private set => SetElementValue(value);
    }

    public string? SourceType
    {
        get => GetElementValue(x => x.SourceType);
        private set => SetElementValue(value);
    }

    public string? PartOfId
    {
        get => GetElementValue(x => x.PartOfId);
        private set => SetElementValue(value);
    }

    public string? PartOfType
    {
        get => GetElementValue(x => x.PartOfType);
        private set => SetElementValue(value);
    }

    /// <summary>
    ///     The SpecificResource wrapper's own id - only meaningful when <see cref="Selector" /> is set.
    /// </summary>
    public string? SpecificResourceId
    {
        get => GetElementValue(x => x.SpecificResourceId);
        private set => SetElementValue(value);
    }

    /// <summary>The first (and typically only) selector. <see cref="Selectors" /> has all of them.</summary>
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
    public IReadOnlyCollection<ISelector> Selectors
    {
        get => Selector is { } first ? [first, .. FurtherSelectors] : [];
        private set
        {
            if (value.FirstOrDefault() is { } first) Selector = first;
            if (value.Count > 1 || FurtherSelectors.Count > 0) FurtherSelectors = [.. value.Skip(1)];
        }
    }

    private IReadOnlyCollection<ISelector> FurtherSelectors
    {
        get => GetElementValue(x => x.FurtherSelectors) ?? [];
        set => SetElementValue(value);
    }

    /// <summary>
    ///     Unofficial community convention (see cookbook recipe 0045-css) for associating a CSS class
    ///     with the SpecificResource wrapper.
    /// </summary>
    public string? StyleClass
    {
        get => GetElementValue(x => x.StyleClass);
        private set => SetElementValue(value);
    }

    public static implicit operator AnnotationTarget(string uri)
    {
        return new AnnotationTarget(uri);
    }

    /// <summary>Replaces all selectors with this one. Use <see cref="AddSelector" /> for a second one.</summary>
    public AnnotationTarget SetSelector(ISelector selector)
    {
        Selectors = [selector];
        return this;
    }

    /// <summary>Adds a selector that describes the same part in another way.</summary>
    public AnnotationTarget AddSelector(ISelector selector)
    {
        Selectors = [.. Selectors, selector];
        return this;
    }

    public AnnotationTarget SetPartOf(string partOfId, string partOfType = "Manifest")
    {
        PartOfId = partOfId;
        PartOfType = partOfType;
        return this;
    }

    public AnnotationTarget SetSpecificResourceId(string specificResourceId)
    {
        SpecificResourceId = specificResourceId;
        return this;
    }

    public AnnotationTarget SetStyleClass(string styleClass)
    {
        StyleClass = styleClass;
        return this;
    }

    public override string ToString()
    {
        return SourceId;
    }
}