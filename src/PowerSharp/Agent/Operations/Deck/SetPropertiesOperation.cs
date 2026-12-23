// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations.Deck;

/// <summary>
/// Sets document properties (<c>setProperties</c>, FR-DOM-402); the same as the members of <see cref="Presentation.Properties"/>. A property that is left out stays; <see langword="null"/> removes it.
/// </summary>
public sealed record SetPropertiesOperation() : DeckOperation("setProperties")
{
    /// <summary>Gets the core properties by name: title, subject, author, keywords, description, category, contentStatus, contentType, language, identifier and version.</summary>
    public IReadOnlyDictionary<string, string?>? Core { get; init; }

    /// <summary>Gets the extended properties by name: company, manager and hyperlinkBase.</summary>
    public IReadOnlyDictionary<string, string?>? Extended { get; init; }

    /// <summary>Gets the custom properties by name.</summary>
    public IReadOnlyDictionary<string, CustomPropertyJson?>? Custom { get; init; }
}

/// <summary>The type of a custom property.</summary>
[SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The members are the type names of the operation (spec 07 section 12.3).")]
[JsonConverter(typeof(CustomPropertyTypeConverter))]
public enum CustomPropertyType
{
    /// <summary>Text.</summary>
    String,

    /// <summary>A whole number of 32 bits.</summary>
    Int32,

    /// <summary>A whole number of 64 bits.</summary>
    Int64,

    /// <summary>A floating-point number.</summary>
    Double,

    /// <summary>True or false.</summary>
    Bool,

    /// <summary>A date and time in the form of ISO 8601.</summary>
    DateTime,
}

/// <summary>Writes <see cref="CustomPropertyType"/> as its camel-case name.</summary>
internal sealed class CustomPropertyTypeConverter() : JsonStringEnumConverter<CustomPropertyType>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>
/// The value of a custom property. In JSON it is a string, a number or a Boolean value, whose type follows from the value, or an object with <c>type</c> and <c>value</c>.
/// </summary>
[JsonConverter(typeof(CustomPropertyJsonConverter))]
public sealed record CustomPropertyJson
{
    /// <summary>Gets the type.</summary>
    public required CustomPropertyType Type { get; init; }

    /// <summary>Gets the value as text in the invariant form: digits, <c>true</c> or <c>false</c>, or a date such as <c>2026-12-22T09:30:00Z</c>.</summary>
    public required string Value { get; init; }

    /// <summary>Converts the value to its type.</summary>
    /// <param name="value">The property value.</param>
    /// <returns><see langword="true"/> when it can be converted.</returns>
    internal bool TryConvert([NotNullWhen(true)] out PropertyValue? value)
    {
        value = Type switch
        {
            CustomPropertyType.String => PropertyValue.From(Value),
            CustomPropertyType.Int32 when int.TryParse(Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) => PropertyValue.From(number),
            CustomPropertyType.Int64 when long.TryParse(Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number) => PropertyValue.From(number),
            CustomPropertyType.Double when double.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) => PropertyValue.From(number),
            CustomPropertyType.Bool when Value is "true" or "false" => PropertyValue.From(Value == "true"),
            CustomPropertyType.DateTime when DateTimeOffset.TryParse(Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset time) && Value.Length >= 10 && Value[4] == '-' => PropertyValue.From(time),
            _ => null,
        };
        return value is not null;
    }
}

/// <summary>Reads and writes <see cref="CustomPropertyJson"/>.</summary>
internal sealed class CustomPropertyJsonConverter : JsonConverter<CustomPropertyJson>
{
    private const string Expected = "A custom property is a string, a number, true or false, or an object with type and value.";

    /// <inheritdoc/>
    public override CustomPropertyJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            return ReadScalar(ref reader);
        }

        CustomPropertyType? type = null;
        CustomPropertyJson? value = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("type"u8) && type is null && reader.Read())
            {
                type = JsonSerializer.Deserialize(ref reader, DeckOperationJsonContext.Default.CustomPropertyType);
            }
            else if (reader.ValueTextEquals("value"u8) && value is null && reader.Read())
            {
                value = ReadScalar(ref reader);
            }
            else
            {
                throw new JsonException(Expected);
            }
        }

        return type is { } given && value is not null ? value with { Type = given } : throw new JsonException(Expected);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, CustomPropertyJson value, JsonSerializerOptions options)
    {
        if (value.Type == CustomPropertyType.String)
        {
            writer.WriteStringValue(value.Value);
            return;
        }

        writer.WriteStartObject();
        writer.WritePropertyName("type"u8);
        JsonSerializer.Serialize(writer, value.Type, DeckOperationJsonContext.Default.CustomPropertyType);
        writer.WriteString("value"u8, value.Value);
        writer.WriteEndObject();
    }

    private static CustomPropertyJson ReadScalar(ref Utf8JsonReader reader)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return new CustomPropertyJson { Type = CustomPropertyType.String, Value = reader.GetString()! };
            case JsonTokenType.True or JsonTokenType.False:
                return new CustomPropertyJson { Type = CustomPropertyType.Bool, Value = reader.TokenType == JsonTokenType.True ? "true" : "false" };
            case JsonTokenType.Number:
                CustomPropertyType type = reader.TryGetInt32(out _) ? CustomPropertyType.Int32 : reader.TryGetInt64(out _) ? CustomPropertyType.Int64 : CustomPropertyType.Double;
                return new CustomPropertyJson { Type = type, Value = Encoding.UTF8.GetString(reader.ValueSpan) };
            default:
                throw new JsonException(Expected);
        }
    }
}

/// <summary>Validates and applies <see cref="SetPropertiesOperation"/>.</summary>
internal static class SetPropertiesOperations
{
    private const string InvalidName = "PSA0701";
    private const string NotConvertible = "PSA0702";
    private const string ReadOnly = "PSA0703";

    private static readonly Dictionary<string, Action<CoreProperties, string?>> s_core = new(StringComparer.Ordinal)
    {
        ["title"] = static (core, value) => core.Title = value,
        ["subject"] = static (core, value) => core.Subject = value,
        ["author"] = static (core, value) => core.Creator = value,
        ["keywords"] = static (core, value) => core.Keywords = value,
        ["description"] = static (core, value) => core.Description = value,
        ["category"] = static (core, value) => core.Category = value,
        ["contentStatus"] = static (core, value) => core.ContentStatus = value,
        ["contentType"] = static (core, value) => core.ContentType = value,
        ["language"] = static (core, value) => core.Language = value,
        ["identifier"] = static (core, value) => core.Identifier = value,
        ["version"] = static (core, value) => core.Version = value,
    };

    private static readonly Dictionary<string, Action<ExtendedProperties, string?>> s_extended = new(StringComparer.Ordinal)
    {
        ["company"] = static (extended, value) => extended.Company = value,
        ["manager"] = static (extended, value) => extended.Manager = value,
        ["hyperlinkBase"] = static (extended, value) => extended.HyperlinkBase = value,
    };

    // What the save writes itself: the statistics, the application and the history of the file.
    private static readonly HashSet<string> s_readOnly = new(StringComparer.Ordinal)
    {
        "application", "appVersion", "slides", "hiddenSlides", "notes", "paragraphs", "words", "characters", "charactersWithSpaces", "lines", "multimediaClips", "pages", "totalEditingTime",
        "presentationFormat", "titlesOfParts", "headingPairs", "lastModifiedBy", "revision", "created", "modified", "lastPrinted",
    };

    /// <summary>Checks the operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void Validate(SetPropertiesOperation operation, ValidationContext context)
    {
        CheckNames(operation.Core, s_core.Keys, context, "/core");
        CheckNames(operation.Extended, s_extended.Keys, context, "/extended");
        foreach ((string name, CustomPropertyJson? property) in operation.Custom ?? new Dictionary<string, CustomPropertyJson?>())
        {
            string pointer = PointerOf("/custom", name);
            if (name.Length is 0 or > CustomPropertyCollection.MaxNameLength || (name.Length > 0 && !TextOperationErrors.CheckCharacters(context, name, pointer, oneParagraph: true)))
            {
                if (name.Length is 0 or > CustomPropertyCollection.MaxNameLength)
                {
                    context.Report(InvalidName, pointer, PsaCodes.Format(InvalidName, null), null, ["1 to 255 characters"], name.Length.ToString(CultureInfo.InvariantCulture) + " characters", "Use a name of 1 to 255 characters.");
                }

                continue;
            }

            if (property is null)
            {
                continue;
            }

            if (!property.TryConvert(out _))
            {
                context.Report(
                    NotConvertible, pointer, PsaCodes.Format(NotConvertible, null), null, [ExpectedOf(property.Type)], MessageText.Sanitize(property.Value),
                    "Give a value of the type, " + ExpectedOf(property.Type) + ", or leave the type out.");
            }
            else if (property.Type == CustomPropertyType.String)
            {
                _ = TextOperationErrors.CheckCharacters(context, property.Value, pointer, oneParagraph: false);
            }
        }
    }

    /// <summary>Applies the operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void Apply(SetPropertiesOperation operation, ApplyContext context)
    {
        context.ReportChanging(ElementRef.Deck);
        DocumentProperties properties = context.Presentation.Properties;
        foreach ((string name, string? value) in operation.Core ?? new Dictionary<string, string?>())
        {
            s_core[name](properties.Core, value);
        }

        foreach ((string name, string? value) in operation.Extended ?? new Dictionary<string, string?>())
        {
            s_extended[name](properties.Extended, value);
        }

        foreach ((string name, CustomPropertyJson? property) in operation.Custom ?? new Dictionary<string, CustomPropertyJson?>())
        {
            if (property is not null && property.TryConvert(out PropertyValue? value))
            {
                _ = properties.Custom.Set(name, value.Value);
            }
            else
            {
                _ = properties.Custom.Remove(name);
            }
        }

        context.ReportChanged(ElementRef.Deck);
    }

    private static void CheckNames(IReadOnlyDictionary<string, string?>? given, IEnumerable<string> known, ValidationContext context, string pointer)
    {
        string[] names = [.. known];
        foreach ((string name, string? value) in given ?? new Dictionary<string, string?>())
        {
            string place = PointerOf(pointer, name);
            if (s_readOnly.Contains(name))
            {
                context.Report(ReadOnly, place, PsaCodes.Format(ReadOnly, null), null, names, name, "Leave it out; saving the presentation writes it.");
            }
            else if (!names.Contains(name, StringComparer.Ordinal))
            {
                context.Report(PsaCodes.SchemaViolation, place, "There is no such property.", null, names, MessageText.Sanitize(name), "Use one of " + string.Join(", ", names) + ", or put the property under custom.");
            }
            else if (value is not null)
            {
                _ = TextOperationErrors.CheckCharacters(context, value, place, oneParagraph: false);
            }
        }
    }

    private static string ExpectedOf(CustomPropertyType type)
    {
        return type switch
        {
            CustomPropertyType.Int32 => "a whole number from -2147483648 to 2147483647",
            CustomPropertyType.Int64 => "a whole number of 64 bits",
            CustomPropertyType.Double => "a finite number",
            CustomPropertyType.Bool => "true or false",
            CustomPropertyType.DateTime => "a date and time such as 2026-12-22T09:30:00Z",
            _ => "text",
        };
    }

    private static string PointerOf(string parent, string name)
    {
        StringBuilder builder = new StringBuilder(parent).Append('/');
        JsonPointerTracker.AppendEscaped(builder, name);
        return builder.ToString();
    }
}
