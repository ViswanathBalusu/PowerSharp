// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface;

/// <summary>
/// Writes an <see cref="ElementRef"/> as its canonical JSON string and reads it back with the strict parser (spec 38 section 4, FR-AIX-104,
/// NFR-AIX-003).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ElementRef"/> names this converter in its <see cref="JsonConverterAttribute"/>, so System.Text.Json source-generated contexts
/// instantiate it directly: no reflection, safe under NativeAOT and trimming. It also converts dictionary keys
/// (<see cref="ReadAsPropertyName"/>, <see cref="WriteAsPropertyName"/>), so a map from refs to values serializes as a JSON object keyed by
/// canonical refs. JSON <c>null</c> reads as a <see langword="null"/> ref.
/// </para>
/// <para>
/// A value that is not a string, or a string that is not a canonical ref, fails with a <see cref="JsonException"/> whose message has the
/// position and reason of <see cref="RefSyntaxError"/>.
/// </para>
/// </remarks>
public sealed class ElementRefJsonConverter : JsonConverter<ElementRef>
{
    /// <inheritdoc/>
    public override ElementRef? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("An element ref is a JSON string such as \"slide:257/shape:4\"; found a token of type " + reader.TokenType.ToString() + ".");
        }

        return ReadText(ref reader);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ElementRef value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteStringValue(value.ToString());
    }

    /// <inheritdoc/>
    public override ElementRef ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ReadText(ref reader);
    }

    /// <inheritdoc/>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, [DisallowNull] ElementRef value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WritePropertyName(value.ToString());
    }

    private static ElementRef ReadText(ref Utf8JsonReader reader)
    {
        string text = reader.GetString() ?? string.Empty;
        if (!ElementRef.TryParse(text, out ElementRef? result, out RefSyntaxError? error))
        {
            throw new JsonException("The string '" + MessageText.Sanitize(text) + "' is not an element ref: " + error + ".");
        }

        return result;
    }
}
