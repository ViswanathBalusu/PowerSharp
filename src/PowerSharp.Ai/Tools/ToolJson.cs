// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Ai;

/// <summary>The JSON of the tools: compact, with the escaping of a <see cref="DeckView"/>, so that hidden characters of a deck stay visible (spec 38 section 5.4).</summary>
internal static class ToolJson
{
    /// <summary>The deepest nesting of arguments.</summary>
    internal const int MaxArgumentDepth = RequestReader.MaxDepth;

    // A view nests as deep as the groups of its shapes.
    private static readonly JsonDocumentOptions s_read = new() { MaxDepth = DeckViewJsonContext.MaxDepth };

    private static readonly JsonWriterOptions s_write = new() { Encoder = DeckViewJsonContext.Encoder, MaxDepth = DeckViewJsonContext.MaxDepth };

    private static readonly JsonWriterOptions s_arguments = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, MaxDepth = MaxArgumentDepth };

    internal static string Write(Action<Utf8JsonWriter> members)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, s_write))
        {
            writer.WriteStartObject();
            members(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    internal static string Write(JsonNode node)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, s_write))
        {
            node.WriteTo(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    internal static JsonObject Read(string json)
    {
        return JsonNode.Parse(json, documentOptions: s_read)!.AsObject();
    }

    internal static void WriteRefs(Utf8JsonWriter writer, string name, IEnumerable<ElementRef> refs)
    {
        writer.WriteStartArray(name);
        foreach (ElementRef item in refs)
        {
            writer.WriteStringValue(item.ToString());
        }

        writer.WriteEndArray();
    }

    internal static string Write(ToolError error)
    {
        return Write(writer =>
        {
            writer.WriteStartObject("error");
            writer.WriteString("code", error.Code);
            writer.WriteString("jsonPointer", error.Pointer);
            writer.WriteString("message", error.Message);
            WriteOptional(writer, "target", error.Target);
            if (error.Expected.Count > 0)
            {
                writer.WriteStartArray("expected");
                foreach (string item in error.Expected)
                {
                    writer.WriteStringValue(item);
                }

                writer.WriteEndArray();
            }

            WriteOptional(writer, "found", error.Found);
            WriteOptional(writer, "hint", error.Hint);
            WriteOptional(writer, "correlationId", error.CorrelationId);
            if (error.Report is { } report)
            {
                writer.WritePropertyName("report");
                writer.WriteRawValue(report);
            }

            writer.WriteEndObject();
        });
    }

    internal static void WriteOptional(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }

    /// <summary>Makes one JSON object of the arguments that a function-calling client gives, which are JSON or plain values.</summary>
    /// <exception cref="ToolFailureException">A value has no JSON form, or the arguments are too large or too deep.</exception>
    internal static JsonElement ReadArguments(IEnumerable<KeyValuePair<string, object?>> arguments, long maxBytes)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer, s_arguments);
        string pointer = string.Empty;
        try
        {
            writer.WriteStartObject();
            foreach ((string name, object? value) in arguments)
            {
                pointer = PointerOf(name);
                writer.WritePropertyName(name);
                WriteValue(writer, value, pointer, 1);
                if (writer.BytesCommitted + writer.BytesPending > maxBytes)
                {
                    throw TooLarge(maxBytes);
                }
            }

            writer.WriteEndObject();
            writer.Flush();
        }
        catch (InvalidOperationException)
        {
            // The writer refuses to nest deeper than its limit.
            throw TooDeep(pointer);
        }

        return JsonElement.Parse(buffer.WrittenSpan, new JsonDocumentOptions { MaxDepth = MaxArgumentDepth });
    }

    internal static string PointerOf(string name)
    {
        return "/" + name.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
    }

    internal static ToolFailureException TooLarge(long maxBytes)
    {
        string limit = maxBytes.ToString(CultureInfo.InvariantCulture);
        return new ToolFailureException(ToolError.Of(PsaCodes.RequestTooLarge, "The arguments may have " + limit + " bytes.") with { Expected = [limit] });
    }

    private static ToolFailureException TooDeep(string pointer)
    {
        return new ToolFailureException(ToolError.Argument(
            pointer, "The arguments nest deeper than " + MaxArgumentDepth.ToString(CultureInfo.InvariantCulture) + " levels."));
    }

    private static void WriteValue(Utf8JsonWriter writer, object? value, string pointer, int depth)
    {
        if (depth > MaxArgumentDepth)
        {
            throw TooDeep(pointer);
        }

        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case JsonElement { ValueKind: JsonValueKind.Undefined }:
                writer.WriteNullValue();
                break;
            case JsonElement element:
                element.WriteTo(writer);
                break;
            case JsonDocument document:
                document.WriteTo(writer);
                break;
            case JsonNode node:
                node.WriteTo(writer);
                break;
            case string text:
                writer.WriteStringValue(text);
                break;
            case bool flag:
                writer.WriteBooleanValue(flag);
                break;
            case int number:
                writer.WriteNumberValue(number);
                break;
            case long number:
                writer.WriteNumberValue(number);
                break;
            case double number when double.IsFinite(number):
                writer.WriteNumberValue(number);
                break;
            case float number when float.IsFinite(number):
                writer.WriteNumberValue(number);
                break;
            case decimal number:
                writer.WriteNumberValue(number);
                break;
            case IEnumerable<KeyValuePair<string, object?>> members:
                writer.WriteStartObject();
                foreach ((string name, object? member) in members)
                {
                    writer.WritePropertyName(name);
                    WriteValue(writer, member, pointer, depth + 1);
                }

                writer.WriteEndObject();
                break;
            case IEnumerable items:
                writer.WriteStartArray();
                foreach (object? item in items)
                {
                    WriteValue(writer, item, pointer, depth + 1);
                }

                writer.WriteEndArray();
                break;
            default:
                throw new ToolFailureException(ToolError.Argument(pointer, "The value has no JSON form."));
        }
    }
}
