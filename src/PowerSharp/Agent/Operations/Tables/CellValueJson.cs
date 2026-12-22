// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>The text of a new cell (spec 13 section 12.3): a string, or an object with <c>text</c> or <c>paragraphs</c>.</summary>
[JsonConverter(typeof(CellValueJsonConverter))]
public sealed record CellValueJson
{
    /// <summary>Gets the text; a line feed starts a paragraph.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the paragraphs, as in <c>setText</c>.</summary>
    public IReadOnlyList<TextParagraphJson>? Paragraphs { get; init; }

    internal TextContentJson Content => new() { Text = Text, Paragraphs = Paragraphs };

    internal static void Validate(CellValueJson? value, ValidationContext context, string pointer)
    {
        if (value is not null)
        {
            TextContent.Validate(value.Content, context, pointer);
        }
    }

    internal static void Apply(CellValueJson? value, TableCell cell, ApplyContext context)
    {
        if (value is not null)
        {
            TextContent.Apply(value.Content, cell.EnsureTextBody(), context);
        }
    }
}

internal sealed class CellValueJsonConverter : JsonConverter<CellValueJson>
{
    public override CellValueJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return new CellValueJson { Text = reader.GetString() };
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("A cell value is a string, null, or an object with text or paragraphs.");
        }

        var value = new CellValueJson();
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            string? name = reader.GetString();
            _ = reader.Read();
            value = name switch
            {
                "text" when reader.TokenType == JsonTokenType.String && value.Paragraphs is null => value with { Text = reader.GetString() },
                "paragraphs" when value.Text is null => value with
                {
                    Paragraphs = JsonSerializer.Deserialize(ref reader, TextContentJsonContext.Default.IReadOnlyListTextParagraphJson),
                },
                _ => throw new JsonException("A cell value object has exactly one of text and paragraphs."),
            };
        }

        return value.Text is null && value.Paragraphs is null ? throw new JsonException("A cell value object has exactly one of text and paragraphs.") : value;
    }

    public override void Write(Utf8JsonWriter writer, CellValueJson value, JsonSerializerOptions options)
    {
        if (value.Paragraphs is { } paragraphs)
        {
            writer.WriteStartObject();
            writer.WritePropertyName("paragraphs");
            JsonSerializer.Serialize(writer, paragraphs, TextContentJsonContext.Default.IReadOnlyListTextParagraphJson);
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteStringValue(value.Text);
        }
    }
}
