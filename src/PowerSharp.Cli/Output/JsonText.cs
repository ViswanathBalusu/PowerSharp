// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Cli.Output;

/// <summary>Writes the JSON results of the commands.</summary>
internal static class JsonText
{
    /// <summary>Writes an object on one line.</summary>
    public static string Write(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Writes a member with a text that can be missing.</summary>
    public static void Optional(this Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }

    /// <summary>Writes a member whose value is JSON already.</summary>
    public static void Raw(this Utf8JsonWriter writer, string name, string json)
    {
        writer.WritePropertyName(name);
        writer.WriteRawValue(json);
    }

    /// <summary>Writes an array with one item for each value.</summary>
    public static void Array<T>(this Utf8JsonWriter writer, string name, System.Collections.Generic.IEnumerable<T> items, Action<T> write)
    {
        writer.WriteStartArray(name);
        foreach (T item in items)
        {
            write(item);
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes the error of an input.</summary>
    public static void Error(this Utf8JsonWriter writer, Failure failure)
    {
        writer.WriteStartObject("error");
        writer.Optional("code", failure.Code);
        writer.WriteString("message", failure.Message);
        writer.WriteNumber("exitCode", failure.ExitCode);
        writer.WriteEndObject();
    }
}
