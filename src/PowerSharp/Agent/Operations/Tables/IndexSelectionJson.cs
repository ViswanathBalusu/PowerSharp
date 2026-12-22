// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>Rows or columns of a table: one index, a range <c>{ "from", "to" }</c> with both ends included, or <c>"all"</c>.</summary>
[JsonConverter(typeof(IndexSelectionJsonConverter))]
public sealed record IndexSelectionJson
{
    /// <summary>Gets the first index, or <see langword="null"/> for all.</summary>
    public int? From { get; init; }

    /// <summary>Gets the last index, or <see langword="null"/> for all.</summary>
    public int? To { get; init; }

    // The first index and the number of indexes, or false when they are not in a grid of this length.
    internal bool TryResolve(int length, out int first, out int count)
    {
        first = From ?? 0;
        int last = To ?? length - 1;
        count = last - first + 1;
        return first >= 0 && last < length && count >= 1;
    }
}

internal sealed class IndexSelectionJsonConverter : JsonConverter<IndexSelectionJson>
{
    private const string Shape = "A selection is an index, an object with from and to, or \"all\".";

    public override IndexSelectionJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int index))
        {
            return new IndexSelectionJson { From = index, To = index };
        }

        if (reader.TokenType == JsonTokenType.String && reader.ValueTextEquals("all"))
        {
            return new IndexSelectionJson();
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException(Shape);
        }

        var selection = new IndexSelectionJson();
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            string? name = reader.GetString();
            _ = reader.Read();
            if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out int value))
            {
                throw new JsonException(Shape);
            }

            selection = name switch
            {
                "from" => selection with { From = value },
                "to" => selection with { To = value },
                _ => throw new JsonException(Shape),
            };
        }

        return selection.From is null || selection.To is null ? throw new JsonException(Shape) : selection;
    }

    public override void Write(Utf8JsonWriter writer, IndexSelectionJson value, JsonSerializerOptions options)
    {
        if (value.From is not { } from)
        {
            writer.WriteStringValue("all");
        }
        else if (from == value.To)
        {
            writer.WriteNumberValue(from);
        }
        else
        {
            writer.WriteStartObject();
            writer.WriteNumber("from", from);
            writer.WriteNumber("to", value.To!.Value);
            writer.WriteEndObject();
        }
    }
}
