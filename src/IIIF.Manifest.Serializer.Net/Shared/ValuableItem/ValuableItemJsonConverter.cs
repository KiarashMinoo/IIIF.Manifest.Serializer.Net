using System.Linq.Expressions;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IIIF.Manifests.Serializer.Shared.ValuableItem;

/// <summary>
///     JSON converter for ValuableItem types that serializes/deserializes as simple string values, or as a 2.x language
///     object (<c>@value</c> and <c>@language</c>) for texts that have a language.
/// </summary>
/// <typeparam name="TValuableItem">The type of ValuableItem to convert.</typeparam>
public sealed class ValuableItemJsonConverter<TValuableItem> : JsonConverter<TValuableItem>
    where TValuableItem : ValuableItem<TValuableItem>
{
    // Resolved and compiled once per closed TValuableItem (Label, Description, Rights, ...) instead
    // of re-resolving the (string) constructor via Activator.CreateInstance on every value read -
    // this type is on the hot path for nearly every IIIF resource (label/summary/rights/etc).
    private static readonly Func<string, TValuableItem> Factory = CreateFactory();

    private static Func<string, TValuableItem> CreateFactory()
    {
        var constructor = typeof(TValuableItem).GetConstructor(
                               BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                               null,
                               [typeof(string)],
                               null)
                           ?? throw new InvalidOperationException($"{typeof(TValuableItem)} has no (string) constructor.");

        var parameter = Expression.Parameter(typeof(string), "value");
        return Expression.Lambda<Func<string, TValuableItem>>(Expression.New(constructor, parameter), parameter).Compile();
    }

    /// <summary>
    ///     Writes a ValuableItem to JSON as a simple string value, or as a language object if it has a language.
    /// </summary>
    /// <param name="writer">The JSON writer.</param>
    /// <param name="value">The ValuableItem to serialize.</param>
    /// <param name="serializer">The JSON serializer.</param>
    public override void WriteJson(JsonWriter writer, TValuableItem? value, JsonSerializer serializer)
    {
        if (value is null || string.IsNullOrEmpty(value.Value))
        {
            writer.WriteNull();
        }
        else if (value is ILanguageTagged { Language: { Length: > 0 } language })
        {
            writer.WriteStartObject();
            writer.WritePropertyName(ILanguageTagged.ValueJName);
            writer.WriteValue(value.Value);
            writer.WritePropertyName(ILanguageTagged.LanguageJName);
            writer.WriteValue(language);
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteValue(value.Value);
        }
    }

    /// <summary>
    ///     Reads a string value from JSON and creates a ValuableItem instance.
    /// </summary>
    /// <param name="reader">The JSON reader.</param>
    /// <param name="objectType">The type of object to deserialize.</param>
    /// <param name="existingValue">The existing value being replaced.</param>
    /// <param name="hasExistingValue">Whether an existing value is present.</param>
    /// <param name="serializer">The JSON serializer.</param>
    /// <returns>A ValuableItem instance, or null if the token is null.</returns>
    public override TValuableItem? ReadJson(JsonReader reader, Type objectType, TValuableItem? existingValue, bool hasExistingValue, JsonSerializer serializer)
    {
        // Handle null tokens
        if (reader.TokenType == JsonToken.Null) return null;

        if (reader.TokenType == JsonToken.StartObject && typeof(ILanguageTagged).IsAssignableFrom(typeof(TValuableItem))) return ReadLanguageObject(reader);

        // Read the string value
        var stringValue = reader.Value?.ToString();

        if (string.IsNullOrEmpty(stringValue)) return null;

        return Factory(stringValue);
    }

    private static TValuableItem? ReadLanguageObject(JsonReader reader)
    {
        var path = reader.Path;

        // A text that looks like a date must stay as it is.
        var dateParseHandling = reader.DateParseHandling;
        reader.DateParseHandling = DateParseHandling.None;
        JObject obj;
        try
        {
            obj = JObject.Load(reader);
        }
        finally
        {
            reader.DateParseHandling = dateParseHandling;
        }

        if (obj[ILanguageTagged.ValueJName] is not JValue value)
            throw new JsonSerializationException($"Expected a text or an object with '{ILanguageTagged.ValueJName}' at '{path}'.");

        var text = (string?)value;
        if (string.IsNullOrEmpty(text)) return null;

        var item = Factory(text);
        if ((string?)(obj[ILanguageTagged.LanguageJName] as JValue) is { Length: > 0 } language) ((ILanguageTagged)(object)item).ApplyLanguage(language);

        return item;
    }
}