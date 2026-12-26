// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.AgentInterface.Operations.Importing;

/// <summary>Reads and writes an enumeration as the tokens of the operations.</summary>
/// <typeparam name="T">The enumeration.</typeparam>
/// <param name="tokens">The tokens in the order of the values from 0.</param>
internal abstract class TokenConverter<T>(params string[] tokens) : JsonConverter<T>
    where T : struct, Enum
{
    /// <inheritdoc/>
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        int index = reader.TokenType == JsonTokenType.String ? Array.IndexOf(tokens, reader.GetString()) : -1;
        return index >= 0 ? (T)Enum.ToObject(typeof(T), index) : throw new JsonException("The value is one of " + string.Join(", ", tokens) + ".");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        int index = Convert.ToInt32(value, CultureInfo.InvariantCulture);
        writer.WriteStringValue(index >= 0 && index < tokens.Length ? tokens[index] : throw new JsonException("The value has no token."));
    }
}
