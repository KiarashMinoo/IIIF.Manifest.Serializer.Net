using IIIF.Manifests.Serializer.Helpers;
using IIIF.Manifests.Serializer.Shared.Service;
using IIIF.Manifests.Serializer.Shared.Trackable.Objects;
using Newtonsoft.Json;

namespace IIIF.Manifests.Serializer.Shared;

public interface IBaseItem
{
    string Id { get; }
    string? Type { get; }
}

public class BaseItem<TBaseItem> : TrackableObject<TBaseItem>, IBaseItem, IContextSupport where TBaseItem : BaseItem<TBaseItem>
{
    public const string DefaultContext = "http://iiif.io/api/presentation/2/context.json";
    public const string ContextJName = "@context";
    public const string IdJName = "@id";
    public const string TypeJName = "@type";
    public const string ServiceJName = "service";

    /// <summary>
    ///     Parameterless constructor for materialization by EF Core (or other reflection-based ORMs) - not for
    ///     application code, which should always go through <see cref="Id" />-taking overloads.
    /// </summary>
    protected internal BaseItem()
    {
    }

    [JsonConstructor]
    protected internal BaseItem(string id)
    {
        Id = id;
        Context = [DefaultContext];
    }

    public BaseItem(string id, string type) : this(id)
    {
        Type = type;
    }

    protected internal BaseItem(string id, string type, string context) : this(id, type)
    {
        Context = [context];
    }

    [JsonProperty(ContextJName)]
    [JsonConverter(typeof(ObjectArrayJsonConverter))]
    public IReadOnlyCollection<string> Context
    {
        // Deliberately bypasses the `x => x.Context` expression overload, which never returns null
        // (it lazily persists an empty collection) - this property's unset default is [DefaultContext],
        // not [], so it needs the raw member-name lookup that still returns null when unset.
        get => GetElementValue<IReadOnlyCollection<string>>(out _, nameof(Context)) ?? [DefaultContext];
        private set => SetElementValue(value);
    }

    [JsonProperty(ServiceJName)]
    [JsonConverter(typeof(ObjectArrayJsonConverter))]
    public IReadOnlyCollection<IBaseService> Service
    {
        get => GetElementValue(x => x.Service);
        private set => SetElementValue(value);
    }

    [JsonProperty(IdJName)]
    public string Id
    {
        get => GetElementValue(x => x.Id)!;
        private set => SetElementValue(value);
    }

    [JsonProperty(TypeJName)]
    public string? Type
    {
        get => GetElementValue(x => x.Type);
        private set => SetElementValue(value);
    }

    string IContextSupport.Context => Context.ElementAt(0);

    internal TBaseItem SetType(string type)
    {
        Type = type;
        return (TBaseItem)this;
    }

    // IDimensionSupport has no setters, and the setters of the types that implement it have no interface in common.
    internal TBaseItem SetDimension(string name, int value)
    {
        return SetElementValue<int?>(value, memberName: name);
    }

    //Context

    public TBaseItem SetContext(IReadOnlyCollection<string> context)
    {
        Context = context;
        return (TBaseItem)this;
    }

    public TBaseItem SetContext(string context)
    {
        return SetContext([context]);
    }

    public TBaseItem AddContext(string context)
    {
        return SetContext(Context.With(context));
    }

    public TBaseItem RemoveContext(string context)
    {
        return SetContext(Context.Without(context));
    }

    //Service

    public TBaseItem SetService(IReadOnlyCollection<IBaseService> services)
    {
        Service = [.. services];
        return (TBaseItem)this;
    }

    public TBaseItem SetService<TService>(TService service) where TService : IBaseService
    {
        Service = [service];
        return (TBaseItem)this;
    }

    public TBaseItem AddService<TService>(TService service) where TService : IBaseService
    {
        Service = Service.With(service);
        return (TBaseItem)this;
    }

    public TBaseItem RemoveService<TService>(TService service) where TService : IBaseService
    {
        Service = Service.Without(service);
        return (TBaseItem)this;
    }
}