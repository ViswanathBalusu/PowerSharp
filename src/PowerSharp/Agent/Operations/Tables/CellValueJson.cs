// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>The value of a cell (<c>CellValue</c> of spec 13 section 12.3, FR-TBL-401): a string, or an object with <c>text</c> or <c>paragraphs</c>, <c>format</c> or both.</summary>
[JsonConverter(typeof(CellValueJsonConverter))]
public sealed record CellValueJson
{
    /// <summary>Gets the text; a line feed starts a paragraph.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the paragraphs, as in <c>setText</c>.</summary>
    public IReadOnlyList<TextParagraphJson>? Paragraphs { get; init; }

    /// <summary>Gets the formatting of the cell; without a text the cell keeps the one it has.</summary>
    public CellFormatSpecJson? Format { get; init; }

    private TextContentJson? Content => Text is null && Paragraphs is null ? null : new() { Text = Text, Paragraphs = Paragraphs };

    internal static void Validate(CellValueJson? value, ValidationContext context, string pointer)
    {
        if (value?.Content is { } content)
        {
            TextContent.Validate(content, context, value.Paragraphs is null ? pointer : pointer + "/paragraphs");
        }

        if (value?.Format is { } format)
        {
            CellFormatRequest.Validate(format, context, pointer + "/format");
        }
    }

    internal static void Apply(CellValueJson? value, TableCell cell, ApplyContext context)
    {
        if (value?.Content is { } content)
        {
            TextContent.Apply(content, cell.EnsureTextBody(), context);
        }

        if (value?.Format is { } format)
        {
            CellFormatRequest.Apply(format, cell.Row!.Table!, new TableRange(cell.RowIndex, cell.ColumnIndex, 1, 1), context);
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
            throw new JsonException("A cell value is a string, null, or an object with text or paragraphs, format or both.");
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
                "format" => value with { Format = JsonSerializer.Deserialize(ref reader, TableOperationJsonContext.Default.CellFormatSpecJson) },
                _ => throw new JsonException("A cell value object has text or paragraphs, format or both, and nothing else."),
            };
        }

        return value.Text is null && value.Paragraphs is null && value.Format is null ? throw new JsonException("A cell value object has text or paragraphs, format or both, and nothing else.") : value;
    }

    public override void Write(Utf8JsonWriter writer, CellValueJson value, JsonSerializerOptions options)
    {
        if (value.Paragraphs is null && value.Format is null)
        {
            writer.WriteStringValue(value.Text);
            return;
        }

        writer.WriteStartObject();
        if (value.Paragraphs is { } paragraphs)
        {
            writer.WritePropertyName("paragraphs");
            JsonSerializer.Serialize(writer, paragraphs, TextContentJsonContext.Default.IReadOnlyListTextParagraphJson);
        }
        else if (value.Text is { } text)
        {
            writer.WriteString("text", text);
        }

        if (value.Format is { } format)
        {
            writer.WritePropertyName("format");
            JsonSerializer.Serialize(writer, format, TableOperationJsonContext.Default.CellFormatSpecJson);
        }

        writer.WriteEndObject();
    }
}
