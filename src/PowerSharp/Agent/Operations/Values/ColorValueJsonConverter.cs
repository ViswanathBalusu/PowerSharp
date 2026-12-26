// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Reads a <see cref="ColorValueJson"/> from a JSON string or object and writes it back in the shortest form that says the same
/// (spec 10 section 12.3, FR-FMT-401): a string for a plain color, an object for a color with adjustments.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ColorValueJson"/> names this converter in its <see cref="JsonConverterAttribute"/>, so System.Text.Json source-generated contexts
/// instantiate it directly: no reflection, safe under NativeAOT and trimming. Reading and writing never depend on the current culture. JSON
/// <c>null</c> reads as a <see langword="null"/> value.
/// </para>
/// <para>
/// A value that is not a color fails with a <see cref="JsonException"/> whose message starts with the template of the code (<c>PSA0404</c>, <c>PSA0405</c>, <c>PSA0410</c> for a string, <c>PSA1001</c> for an object) and says what is allowed;
/// <see cref="RequestReader"/> reports it as that code, with the JSON Pointer of the value or of the wrong member of a color object, the
/// nearest theme slot and preset color names, and a hint.
/// </para>
/// </remarks>
public sealed class ColorValueJsonConverter : JsonConverter<ColorValueJson>
{
    // A JSON string escapes a character in at most six bytes (\uXXXX); a longer string cannot be a color of 1,024 characters.
    private const int MaxRawBytes = 6 * 1024;

    /// <inheritdoc/>
    public override ColorValueJson? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        ValueFailure? failure;
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                int raw = reader.HasValueSequence ? (int)Math.Min(reader.ValueSequence.Length, int.MaxValue) : reader.ValueSpan.Length;
                if (raw > MaxRawBytes)
                {
                    throw new ValueLiteralException(ColorLiteralParser.TooLong(raw));
                }

                string text = reader.GetString() ?? string.Empty;
                if (ColorLiteralParser.TryParse(text.AsSpan(), out ColorSpec? fromText, out failure))
                {
                    return ColorValueJson.Wrap(fromText);
                }

                throw new ValueLiteralException(failure);
            case JsonTokenType.StartObject:
                var element = JsonElement.ParseValue(ref reader);
                if (ColorLiteralJson.TryParse(element, out ColorSpec? fromObject, out failure))
                {
                    return ColorValueJson.Wrap(fromObject);
                }

                throw new ValueLiteralException(failure);
            default:
                throw new ValueLiteralException(ColorLiteralParser.WrongType(Kind(reader.TokenType)));
        }
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ColorValueJson value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        ColorLiteralJson.Write(writer, value.Color);
    }

    private static string Kind(JsonTokenType token)
    {
        return token switch
        {
            JsonTokenType.StartArray => "array",
            JsonTokenType.True or JsonTokenType.False => "boolean",
            JsonTokenType.Number => "number",
            _ => "null",
        };
    }
}
