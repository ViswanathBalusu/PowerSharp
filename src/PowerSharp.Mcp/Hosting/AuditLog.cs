// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using PowerSharp.Ai;

namespace PowerSharp.Mcp.Hosting;

/// <summary>Writes the audit log (NFR-NFR-180). Only hashes, names of tools and codes go into it.</summary>
internal sealed class AuditLog : IDisposable
{
    private const string ApplyOperations = "apply_operations";

    private readonly Lock _lock = new();
    private readonly FileStream _file;
    private readonly TimeProvider _clock;
    private readonly Action<Exception, string>? _failed;

    /// <summary>Opens the log. A log that cannot be written shows at the start and not after the first change.</summary>
    /// <exception cref="IOException">The file cannot be opened.</exception>
    /// <exception cref="UnauthorizedAccessException">The file must not be written.</exception>
    internal AuditLog(McpAuditOptions options, TimeProvider clock, Action<Exception, string>? failed)
    {
        _file = new FileStream(options.File, new FileStreamOptions { Mode = FileMode.Append, Access = FileAccess.Write, Share = FileShare.Read, BufferSize = 0 });
        _clock = clock;
        _failed = failed;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _file.Dispose();
        }
    }

    /// <summary>Gets whether a call belongs into the log: it can change something, and it is no dry run.</summary>
    internal static bool Covers(PowerSharpToolFunction tool, IReadOnlyDictionary<string, JsonElement> arguments)
    {
        return !tool.Annotations.ReadOnly && !(tool.Name == ApplyOperations && arguments.TryGetValue("dryRun", out JsonElement dryRun) && dryRun.ValueKind == JsonValueKind.True);
    }

    /// <summary>Adds the line of a call.</summary>
    /// <param name="session">The random name of the session.</param>
    /// <param name="tool">The name of the tool.</param>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="outcome">What the tool answered, or <see langword="null"/> when the call was cancelled.</param>
    internal void Write(string session, string tool, IReadOnlyDictionary<string, JsonElement> arguments, ToolOutcome? outcome)
    {
        string? code = outcome is { IsError: true } ? CodeOf(outcome.Json) : null;
        var line = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(line))
        {
            writer.WriteStartObject();
            writer.WriteString("time", _clock.GetUtcNow().UtcDateTime);
            writer.WriteString("session", session);
            writer.WriteString("tool", tool);
            writer.WriteStartArray("operations");
            foreach (string hash in HashesOf(tool, arguments))
            {
                writer.WriteStringValue(hash);
            }

            writer.WriteEndArray();
            writer.WriteString("outcome", outcome is null ? "cancelled" : !outcome.IsError ? "applied" : code == ToolError.ApprovalRefused ? "denied" : "failed");
            if (code is not null)
            {
                writer.WriteString("code", code);
            }

            writer.WriteEndObject();
        }

        line.Write("\n"u8);
        try
        {
            lock (_lock)
            {
                _file.Write(line.WrittenSpan);
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The change is made; the call cannot fail any more. The host learns that the log has a gap.
            _failed?.Invoke(exception, RandomNumberGenerator.GetHexString(32, lowercase: true));
        }
    }

    // The operations of a batch one by one; for another tool the call without its deck, whose handle is a secret and differs each time.
    private static IEnumerable<string> HashesOf(string tool, IReadOnlyDictionary<string, JsonElement> arguments)
    {
        if (tool == ApplyOperations)
        {
            return arguments.TryGetValue("ops", out JsonElement operations) && operations.ValueKind == JsonValueKind.Array
                ? operations.EnumerateArray().Select(static operation => Hash(writer => WriteSorted(writer, operation)))
                : [];
        }

        return
        [
            Hash(writer =>
            {
                writer.WriteStartObject();
                writer.WriteString("tool", tool);
                foreach ((string name, JsonElement value) in arguments.Where(static item => item.Key != "deck").OrderBy(static item => item.Key, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(name);
                    WriteSorted(writer, value);
                }

                writer.WriteEndObject();
            }),
        ];
    }

    private static string Hash(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { MaxDepth = 1024 }))
        {
            write(writer);
        }

        return Convert.ToHexStringLower(SHA256.HashData(buffer.WrittenSpan));
    }

    // The order of the members and the white space do not change what an operation does, so they do not change the hash either.
    private static void WriteSorted(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (JsonProperty member in value.EnumerateObject().OrderBy(static member => member.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(member.Name);
                    WriteSorted(writer, member.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (JsonElement item in value.EnumerateArray())
                {
                    WriteSorted(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    // The code of an error object, or of the first error of a rejected batch. Only a code gets into the log, whatever is in the place of one.
    private static string? CodeOf(string json)
    {
        var root = JsonElement.Parse(json, new JsonDocumentOptions { MaxDepth = 1024 });
        JsonElement error = root.TryGetProperty("error", out JsonElement single) ? single
            : root.TryGetProperty("errors", out JsonElement errors) && errors.ValueKind == JsonValueKind.Array ? errors.EnumerateArray().FirstOrDefault()
            : default;
        return error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out JsonElement code) && code.ValueKind == JsonValueKind.String
            && code.GetString() is { Length: 7 } text && text.StartsWith("PS", StringComparison.Ordinal) && text.All(char.IsAsciiLetterOrDigit)
            ? text
            : null;
    }
}
