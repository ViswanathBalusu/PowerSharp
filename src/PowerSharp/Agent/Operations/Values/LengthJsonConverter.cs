// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Reads a <see cref="LengthJson"/> from a JSON integer (EMU) or a string with a unit or a percent, and writes it back as an integer
/// number of EMU, or as the canonical percent string for a percent (spec 09 section 12.3, FR-SHP-401; NFR-AIX-003).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="LengthJson"/> names this converter in its <see cref="JsonConverterAttribute"/>, so System.Text.Json source-generated contexts
/// instantiate it directly: no reflection, safe under NativeAOT and trimming. Reading and writing never depend on the current culture. JSON
/// <c>null</c> reads as a <see langword="null"/> length.
/// </para>
/// <para>
/// A value that is not a length fails with a <see cref="JsonException"/> whose message starts with the operation error code (<c>PSA0401</c>,
/// <c>PSA0407</c> or <c>PSA0410</c>) and says what is allowed; <see cref="RequestReader"/> reports it as that code with the JSON Pointer
/// of the value.
/// </para>
/// </remarks>
public sealed class LengthJsonConverter : JsonConverter<LengthJson>
{
    // A JSON string escapes a character in at most six bytes (\uXXXX); a longer string cannot be a length of 1,024 characters.
    private const int MaxRawBytes = 6 * LengthJson.MaxTextLength;

    /// <inheritdoc/>
    public override LengthJson? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Number:
                if (reader.TryGetInt64(out long emu))
                {
                    return LengthJson.FromEmu(emu);
                }

                throw new ValueLiteralException(UnitLiterals.LengthNumber(System.Text.Encoding.UTF8.GetString(reader.HasValueSequence ? System.Buffers.BuffersExtensions.ToArray(reader.ValueSequence) : reader.ValueSpan)));
            case JsonTokenType.String:
                int raw = reader.HasValueSequence ? (int)Math.Min(reader.ValueSequence.Length, int.MaxValue) : reader.ValueSpan.Length;
                if (raw > MaxRawBytes)
                {
                    throw new ValueLiteralException(LiteralErrors.LongerThanAllowed("length", raw, "bytes"));
                }

                string text = reader.GetString() ?? string.Empty;
                if (LengthJson.TryParse(text.AsSpan(), out LengthJson? value, out ValueFailure? failure))
                {
                    return value;
                }

                throw new ValueLiteralException(failure);
            default:
                throw new ValueLiteralException(UnitLiterals.LengthType(Kind(reader.TokenType)));
        }
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, LengthJson value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        if (value.AbsoluteLength is { } length)
        {
            writer.WriteNumberValue(length.Emu);
        }
        else
        {
            writer.WriteStringValue(value.ToString());
        }
    }

    private static string Kind(JsonTokenType token)
    {
        return token switch
        {
            JsonTokenType.StartObject => "object",
            JsonTokenType.StartArray => "array",
            JsonTokenType.True or JsonTokenType.False => "boolean",
            _ => "null",
        };
    }
}
