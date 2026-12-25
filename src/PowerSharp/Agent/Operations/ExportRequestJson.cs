// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>Reads the parts of an export request, and says where a request is wrong (spec 27 FR-PDF-493).</summary>
internal static class ExportRequestJson
{
    private const int MaxFoundLength = 64;

    /// <summary>Reads a part of a request.</summary>
    /// <param name="json">The JSON of the part.</param>
    /// <param name="contract">The metadata of its type.</param>
    /// <param name="prefix">The JSON Pointer of the part in the request.</param>
    /// <param name="value">What was read.</param>
    /// <param name="error">The error, without the value that is wrong unless it is one of a list of names: a request can have a secret in the wrong place.</param>
    /// <returns><see langword="true"/> when it was read.</returns>
    public static bool TryRead<T>(JsonElement json, JsonTypeInfo<T> contract, string prefix, [NotNullWhen(true)] out T? value, [NotNullWhen(false)] out OpError? error)
        where T : class
    {
        value = null;
        if (json.ValueKind != JsonValueKind.Object)
        {
            error = Error(PsaCodes.SchemaViolation, prefix, "An object is expected.", ["object"], KindOf(json));
            return false;
        }

        if (FindUnknown(json, contract, prefix) is { } unknown)
        {
            error = unknown;
            return false;
        }

        try
        {
            value = json.Deserialize(contract)!;
            error = null;
            return true;
        }
        catch (JsonException exception)
        {
            var tracker = new JsonPointerTracker();
            string pointer = tracker.TryAppendJsonPath(exception.Path) < 0 ? prefix : prefix + tracker;
            error = Describe(json, contract, pointer, pointer[prefix.Length..]);
            return false;
        }
    }

    /// <summary>Makes an error at a place of the request.</summary>
    public static OpError Error(string code, string pointer, string detail, IReadOnlyList<string>? expected = null, string? found = null, string? hint = null, string? target = null)
    {
        return new OpError(code, null, null, pointer, PsaCodes.Format(code, detail), target, expected ?? [], found, hint ?? PsaCodes.DefaultHint(code));
    }

    /// <summary>Tells whether a member is there and <c>null</c>, which some options tell from a missing one: a resolution of <c>null</c> keeps every pixel.</summary>
    /// <param name="json">The JSON of the part.</param>
    /// <param name="path">The names that lead to the member.</param>
    public static bool IsNull(JsonElement json, params ReadOnlySpan<string> path)
    {
        foreach (string name in path)
        {
            if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty(name, out json))
            {
                return false;
            }
        }

        return json.ValueKind == JsonValueKind.Null;
    }

    /// <summary>Gets the camel-case names of an enumeration.</summary>
    public static IReadOnlyList<string> NamesOf(Type type)
    {
        return [.. Enum.GetNames(type).Select(JsonNamingPolicy.CamelCase.ConvertName)];
    }

    private static OpError? FindUnknown(JsonElement json, JsonTypeInfo contract, string prefix)
    {
        foreach (JsonProperty member in json.EnumerateObject())
        {
            JsonPropertyInfo? property = contract.Properties.FirstOrDefault(item => item.Name == member.Name);
            string pointer = prefix + "/" + member.Name.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
            if (property is null)
            {
                return Error(
                    PsaCodes.SchemaViolation, MessageText.Sanitize(pointer), "The member does not exist.", [.. contract.Properties.Select(static item => item.Name)], MessageText.Sanitize(member.Name), "Leave the member out, or use one that exists.");
            }

            JsonTypeInfo inner = contract.Options.GetTypeInfo(property.PropertyType);
            if (inner.Kind == JsonTypeInfoKind.Object && member.Value.ValueKind == JsonValueKind.Object && FindUnknown(member.Value, inner, pointer) is { } nested)
            {
                return nested;
            }

            if (inner is { Kind: JsonTypeInfoKind.Enumerable, ElementType: { } element } && member.Value.ValueKind == JsonValueKind.Array
                && contract.Options.GetTypeInfo(element) is { Kind: JsonTypeInfoKind.Object } item)
            {
                int index = 0;
                foreach (JsonElement value in member.Value.EnumerateArray())
                {
                    if (value.ValueKind == JsonValueKind.Object && FindUnknown(value, item, pointer + "/" + index.ToString(CultureInfo.InvariantCulture)) is { } inside)
                    {
                        return inside;
                    }

                    index++;
                }
            }
        }

        return null;
    }

    private static OpError Describe(JsonElement json, JsonTypeInfo contract, string pointer, string inside)
    {
        JsonElement at = json;
        Type? type = contract.Type;
        foreach (string segment in inside.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            JsonTypeInfo? info = type is null ? null : contract.Options.GetTypeInfo(type);
            type = info?.Kind switch
            {
                JsonTypeInfoKind.Object => info.Properties.FirstOrDefault(item => item.Name == segment)?.PropertyType,
                JsonTypeInfoKind.Enumerable => info.ElementType,
                _ => null,
            };
            if (at.ValueKind == JsonValueKind.Object && at.TryGetProperty(segment, out JsonElement member))
            {
                at = member;
            }
            else if (at.ValueKind == JsonValueKind.Array && int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < at.GetArrayLength())
            {
                at = at[index];
            }
        }

        type = type is null ? null : Nullable.GetUnderlyingType(type) ?? type;
        if (inside.Length == 0)
        {
            string[] missing = [.. contract.Properties.Where(item => item.IsRequired && !json.TryGetProperty(item.Name, out _)).Select(static item => item.Name)];
            return Error(PsaCodes.SchemaViolation, pointer, missing.Length == 0 ? "The object is not valid." : "A member is missing: " + string.Join(", ", missing) + ".", missing);
        }

        if (type is { IsEnum: true })
        {
            return Error(PsaCodes.SchemaViolation, pointer, "The value is not one of the names.", NamesOf(type), FoundText(at));
        }

        return type is not null && contract.Options.GetTypeInfo(type).Kind == JsonTypeInfoKind.Object
            ? Error(PsaCodes.SchemaViolation, pointer, at.ValueKind == JsonValueKind.Object ? "A member is missing." : "An object is expected.", ["object"], KindOf(at))
            : Error(PsaCodes.SchemaViolation, pointer, "The value does not have the type of the member.", type is null ? null : [NameOf(type)], KindOf(at));
    }

    private static string NameOf(Type type)
    {
        return Type.GetTypeCode(type) switch
        {
            TypeCode.Boolean => "boolean",
            TypeCode.Int32 or TypeCode.Int64 => "integer",
            TypeCode.Single or TypeCode.Double => "number",
            TypeCode.String => "string",
            _ when type == typeof(DateTimeOffset) => "date-time",
            _ when type == typeof(Guid) => "uuid",
            _ => "array",
        };
    }

    private static string KindOf(JsonElement element)
    {
        return element.ValueKind is JsonValueKind.True or JsonValueKind.False ? "boolean" : JsonNamingPolicy.CamelCase.ConvertName(element.ValueKind.ToString());
    }

    private static string FoundText(JsonElement element)
    {
        string text = element.ValueKind == JsonValueKind.String ? element.GetString()! : KindOf(element);
        return MessageText.Sanitize(text.Length > MaxFoundLength ? text[..MaxFoundLength] : text);
    }

    /// <summary>Writes the camel-case names of an enumeration, and refuses numbers and other texts.</summary>
    internal sealed class Names<T>() : JsonStringEnumConverter<T>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        where T : struct, Enum;
}
