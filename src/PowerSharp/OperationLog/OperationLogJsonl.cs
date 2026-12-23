// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.History;

/// <summary>
/// Writes and reads an operation log as JSON Lines (spec 40 EN-14, FR-ENH-261): one <see cref="OperationLogEntry"/> per line, as UTF-8
/// without a byte order mark, every line ended by LF. Each line matches the published schema <c>operation-log-entry</c>
/// (<c>schemas/agent/operation-log-entry.schema.json</c>). The operations are written and read as their exact JSON text, so that an entry
/// that was written reads back equal.
/// </summary>
/// <remarks>The members keep no state and are safe to use from any thread.</remarks>
public static class OperationLogJsonl
{
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Writes the entries, one line each, to a stream. The stream is left open.</summary>
    /// <param name="entries">The entries, in the order of the lines.</param>
    /// <param name="destination">A writable stream.</param>
    /// <exception cref="ArgumentNullException">An argument or an entry is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <see cref="OperationLogEntry.OperationsJson"/> of an entry is not a JSON array, or has a line break.
    /// </exception>
    public static void Write(IEnumerable<OperationLogEntry> entries, Stream destination)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(destination);
        foreach (OperationLogEntry entry in entries)
        {
            ArgumentNullException.ThrowIfNull(entry, nameof(entries));
            if (entry.OperationsJson.AsSpan().IndexOfAny('\r', '\n') >= 0)
            {
                throw new ArgumentException("The operations of an entry must be compact JSON without line breaks.", nameof(entries));
            }

            byte[] line;
            try
            {
                line = JsonSerializer.SerializeToUtf8Bytes(
                    new OperationLogLine
                    {
                        Sequence = entry.Sequence,
                        Timestamp = entry.Timestamp,
                        Actor = entry.Actor,
                        VersionBefore = entry.VersionBefore,
                        VersionAfter = entry.VersionAfter,
                        Operations = entry.OperationsJson,
                    },
                    OperationLogJsonContext.Default.OperationLogLine);
            }
            catch (JsonException exception)
            {
                throw new ArgumentException("The operations of an entry must be a JSON array.", nameof(entries), exception);
            }

            destination.Write(line);
            destination.WriteByte((byte)'\n');
        }
    }

    /// <summary>Returns the entries as JSON Lines text, each line ended by LF.</summary>
    /// <param name="entries">The entries, in the order of the lines.</param>
    /// <returns>The text; empty when there is no entry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> or an entry is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <see cref="OperationLogEntry.OperationsJson"/> of an entry is not a JSON array, or has a line break.
    /// </exception>
    public static string ToText(IEnumerable<OperationLogEntry> entries)
    {
        using var buffer = new MemoryStream();
        Write(entries, buffer);
        return s_utf8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    /// <summary>Reads JSON Lines from the current position of a stream to its end. The stream is left open.</summary>
    /// <param name="source">A readable stream of UTF-8 text; a byte order mark at the start and CR before LF are accepted.</param>
    /// <returns>The entries, in the order of the lines.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharpException">
    /// A line is not one entry (<c>PSA3805</c>): it is empty, is not JSON, lacks a member, has another one or a wrong value.
    /// <see cref="PowerSharpException.Location"/> has the line number, 1 for the first line.
    /// </exception>
    public static IReadOnlyList<OperationLogEntry> Read(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var buffer = new MemoryStream();
        source.CopyTo(buffer);
        return Read(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    /// <summary>Reads JSON Lines from text.</summary>
    /// <param name="text">The text; CR before LF is accepted.</param>
    /// <returns>The entries, in the order of the lines.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharpException">A line is not one entry (<c>PSA3805</c>); the location has the line number.</exception>
    public static IReadOnlyList<OperationLogEntry> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Read(Encoding.UTF8.GetBytes(text));
    }

    private static List<OperationLogEntry> Read(ReadOnlySpan<byte> text)
    {
        if (text.StartsWith(Encoding.UTF8.Preamble))
        {
            text = text[Encoding.UTF8.Preamble.Length..];
        }

        var entries = new List<OperationLogEntry>();
        for (int number = 1; !text.IsEmpty; number++)
        {
            int end = text.IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? text : text[..end];
            text = end < 0 ? [] : text[(end + 1)..];
            if (line.EndsWith((byte)'\r'))
            {
                line = line[..^1];
            }

            entries.Add(ReadLine(line, number));
        }

        return entries;
    }

    private static OperationLogEntry ReadLine(ReadOnlySpan<byte> line, int number)
    {
        OperationLogLine? read;
        try
        {
            read = JsonSerializer.Deserialize(line, OperationLogJsonContext.Default.OperationLogLine);
        }
        catch (JsonException exception)
        {
            throw Malformed(number, "it is not an entry object of the operation log schema", exception);
        }

        if (read is null)
        {
            throw Malformed(number, "it is null");
        }

        if (read.Sequence < 1 || read.VersionBefore < 0 || read.VersionAfter < 0)
        {
            throw Malformed(number, "a sequence number or version is out of range");
        }

        try
        {
            OperationLogOptions.CheckActor(read.Actor, nameof(read.Actor));
        }
        catch (ArgumentException exception)
        {
            throw Malformed(number, "the actor is not valid", exception);
        }

        return new OperationLogEntry(read.Sequence, read.Timestamp, read.Actor, read.VersionBefore, read.VersionAfter, read.Operations);
    }

    private static PowerSharpException Malformed(int number, string reason, Exception? inner = null)
    {
        return new PowerSharpException(
            DiagnosticCode.Parse(PsaCodes.SchemaViolation, CultureInfo.InvariantCulture),
            string.Create(CultureInfo.InvariantCulture, $"Line {number} of the operation log cannot be read: {reason}."),
            new DiagnosticLocation(Line: number),
            inner);
    }
}

/// <summary>One line of the JSON Lines form of an operation log.</summary>
internal sealed class OperationLogLine
{
    [JsonRequired]
    public long Sequence { get; set; }

    [JsonRequired]
    public DateTimeOffset Timestamp { get; set; }

    public string? Actor { get; set; }

    [JsonRequired]
    public long VersionBefore { get; set; }

    [JsonRequired]
    public long VersionAfter { get; set; }

    [JsonRequired]
    [JsonConverter(typeof(OperationsTextConverter))]
    public string Operations { get; set; } = string.Empty;
}

/// <summary>Carries the operations of an entry as their exact JSON text: an array of objects that each name an operation.</summary>
internal sealed class OperationsTextConverter : JsonConverter<string>
{
    public override bool HandleNull => true;

    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        Check(document.RootElement);
        return document.RootElement.GetRawText();
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        using (var document = JsonDocument.Parse(value))
        {
            Check(document.RootElement);
        }

        writer.WriteRawValue(value, skipInputValidation: true);
    }

    private static void Check(JsonElement operations)
    {
        if (operations.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("The operations are not an array.");
        }

        foreach (JsonElement operation in operations.EnumerateArray())
        {
            if (operation.ValueKind != JsonValueKind.Object || !operation.TryGetProperty("op", out JsonElement name) || name.ValueKind != JsonValueKind.String)
            {
                throw new JsonException("An operation is not an object with a string member 'op'.");
            }
        }
    }
}

/// <summary>The source-generated metadata of <see cref="OperationLogLine"/>.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false,
    MaxDepth = 128)]
[JsonSerializable(typeof(OperationLogLine))]
internal sealed partial class OperationLogJsonContext : JsonSerializerContext;
