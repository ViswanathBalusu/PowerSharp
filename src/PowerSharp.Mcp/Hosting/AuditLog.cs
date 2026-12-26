// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Mcp.Server;

namespace PowerSharp.Mcp.Hosting;

/// <summary>Writes the audit log (NFR-NFR-180). Only hashes, names of tools and codes go into it.</summary>
internal sealed class AuditLog : IDisposable
{
    private const string ApplyOperations = "apply_operations";

    private readonly Lock _lock = new();
    private readonly FileStream _file;
    private readonly TimeProvider _clock;
    private readonly Action<Exception, string> _failed;

    /// <summary>Opens the log. A log that cannot be written shows at the start and not after the first change.</summary>
    /// <exception cref="IOException">The file cannot be opened.</exception>
    /// <exception cref="UnauthorizedAccessException">The file must not be written.</exception>
    internal AuditLog(McpAuditOptions options, TimeProvider clock, Action<Exception, string> failed)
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

    /// <summary>Gets whether a call belongs into the log: it can change something, and it is no dry run. Nobody knows what a tool of the host does, so it belongs there.</summary>
    internal static bool Covers(AIFunction tool, IReadOnlyDictionary<string, JsonElement> arguments)
    {
        return tool is not PowerSharpToolFunction { Annotations.ReadOnly: true } && !(tool.Name is ApplyOperations or ExportTool.ToolName && arguments.TryGetValue("dryRun", out JsonElement dryRun) && dryRun.ValueKind == JsonValueKind.True);
    }

    /// <summary>Adds the line of a call.</summary>
    /// <param name="session">The random name of the session.</param>
    /// <param name="tool">The name of the tool.</param>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="result">What the tool answered, or <see langword="null"/> when the call was cancelled.</param>
    internal void Write(string session, string tool, IReadOnlyDictionary<string, JsonElement> arguments, McpToolResult? result)
    {
        try
        {
            Add(session, tool, arguments, result);
        }
        catch (Exception exception)
        {
            // The change is made; the call cannot fail any more. The host learns that the log has a gap.
            _failed(exception, RandomNumberGenerator.GetHexString(32, lowercase: true));
        }
    }

    private void Add(string session, string tool, IReadOnlyDictionary<string, JsonElement> arguments, McpToolResult? result)
    {
        string? code = result is { IsError: true } ? CodeOf(result.Text) : null;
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
            writer.WriteString("outcome", result is null ? "cancelled" : !result.IsError ? "applied" : ToolError.IsApprovalRefusal(code) ? "denied" : "failed");
            if (code is not null)
            {
                writer.WriteString("code", code);
            }

            writer.WriteEndObject();
        }

        line.Write("\n"u8);
        lock (_lock)
        {
            _file.Write(line.WrittenSpan);
        }
    }

    // The operations of a batch one by one; for another tool the call without its deck, whose handle is a secret and differs each time.
    private static IEnumerable<string> HashesOf(string tool, IReadOnlyDictionary<string, JsonElement> arguments)
    {
        if (tool == ApplyOperations)
        {
            return arguments.TryGetValue("ops", out JsonElement operations) && operations.ValueKind == JsonValueKind.Array
                ? operations.EnumerateArray().Select(static operation => Convert.ToHexStringLower(CanonicalJson.Hash(operation)))
                : [];
        }

        if (tool == ExportTool.ToolName && HasPassword(arguments))
        {
            // A short password could be found from the hash of the request.
            arguments = arguments.Where(static item => item.Key != "pdf").ToDictionary(StringComparer.Ordinal);
        }

        return [Convert.ToHexStringLower(CanonicalJson.Hash(tool, arguments, without: "deck"))];
    }

    private static bool HasPassword(IReadOnlyDictionary<string, JsonElement> arguments)
    {
        return arguments.TryGetValue("pdf", out JsonElement pdf) && pdf.ValueKind == JsonValueKind.Object
            && pdf.TryGetProperty("encryption", out JsonElement encryption) && encryption.ValueKind == JsonValueKind.Object
            && (encryption.TryGetProperty("userPassword", out _) || encryption.TryGetProperty("ownerPassword", out _));
    }

    // The code of an error object, or of the first error of a rejected batch. Only a code gets into the log, whatever is in the place of one.
    private static string? CodeOf(string json)
    {
        JsonElement root;
        try
        {
            root = JsonElement.Parse(json, new JsonDocumentOptions { MaxDepth = 1024 });
        }
        catch (JsonException)
        {
            return null;
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        JsonElement error = root.TryGetProperty("error", out JsonElement single) ? single
            : root.TryGetProperty("errors", out JsonElement errors) && errors.ValueKind == JsonValueKind.Array ? errors.EnumerateArray().FirstOrDefault()
            : default;
        return error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out JsonElement code) && code.ValueKind == JsonValueKind.String
            && code.GetString() is { Length: 7 } text && text.StartsWith("PS", StringComparison.Ordinal) && text.All(char.IsAsciiLetterOrDigit)
            ? text
            : null;
    }
}
