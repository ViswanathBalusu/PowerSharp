// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Mcp.Tool;

/// <summary>
/// The file of <c>--config</c>: JSON that follows <c>schemas/mcp/config.schema.json</c>. A member that nobody knows is an error, because a setting for security that is misspelled
/// would otherwise be one that is not set.
/// </summary>
internal static class ConfigurationFile
{
    private const string SchemaName = "config.schema.json";
    private const int MaxBytes = 1 << 20;
    private const int MaxShown = 10;

    /// <summary>Puts the settings of a file over others.</summary>
    /// <param name="path">The file, as an absolute path.</param>
    /// <param name="settings">The settings so far.</param>
    /// <exception cref="ToolException">The file cannot be read or is not valid.</exception>
    internal static ToolSettings Apply(string path, ToolSettings settings)
    {
        JsonElement root = Read(path);
        JsonSchemaValidationResult result = JsonSchemaValidator.Create(Schema()).Validate(root);
        if (!result.IsValid)
        {
            throw new ToolException(
                "The configuration file is not valid:"
                + string.Concat(result.Violations.Take(MaxShown).Select(static violation => "\n  " + (violation.InstancePointer.Length == 0 ? "/" : violation.InstancePointer) + ": " + violation.Message)));
        }

        string directory = Path.GetDirectoryName(path)!;
        return settings with
        {
            Transport = Text(root, "transport") is { } transport ? Names.TransportOf(transport)!.Value : settings.Transport,
            AllowedRoots = root.TryGetProperty("allowedRoots", out JsonElement roots) ? [.. Texts(roots).Select(text => Path.GetFullPath(text, directory))] : settings.AllowedRoots,
            Approval = Text(root, "approval") is { } approval ? Names.ApprovalOf(approval)!.Value : settings.Approval,
            AllowOverwrite = Flag(root, "allowOverwrite") ?? settings.AllowOverwrite,
            AcceptLegacyClients = Flag(root, "acceptLegacyClients") ?? settings.AcceptLegacyClients,
            AuditLog = PathOf(root, "auditLog", directory) ?? settings.AuditLog,
            Preset = root.TryGetProperty("limits", out JsonElement limits) && Text(limits, "preset") is { } preset ? Names.PresetOf(preset)!.Value : settings.Preset,
            Limits = root.TryGetProperty("limits", out limits) ? ReadLimits(limits, settings.Limits) : settings.Limits,
            Http = root.TryGetProperty("http", out JsonElement http) ? ReadHttp(http, settings.Http, directory) : settings.Http,
        };
    }

    /// <summary>Gives the schema of the file.</summary>
    internal static JsonElement Schema()
    {
        using Stream stream = typeof(ConfigurationFile).Assembly.GetManifestResourceStream(SchemaName) ?? throw new InvalidOperationException("The program has no schema of its configuration.");
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.Clone();
    }

    private static JsonElement Read(string path)
    {
        try
        {
            byte[] bytes = SmallFile.Read(path, MaxBytes);
            ReadOnlyMemory<byte> text = bytes.AsSpan().StartsWith("\uFEFF"u8) ? bytes.AsMemory(3) : bytes;
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false, CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return document.RootElement.Clone();
        }
        catch (JsonException exception)
        {
            // The text of the exception can show what is in the file.
            throw new ToolException("The configuration file is not valid JSON" + (exception.LineNumber is { } line ? string.Create(CultureInfo.InvariantCulture, $", line {line + 1}") : string.Empty) + ".");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ToolException("The configuration file '" + path + "' cannot be read.");
        }
    }

    private static McpServerLimits ReadLimits(JsonElement json, McpServerLimits limits)
    {
        return limits with
        {
            MaxOpenDecks = (int)(Number(json, "openDecks") ?? limits.MaxOpenDecks),
            MaxFileBytes = Number(json, "fileBytes") ?? limits.MaxFileBytes,
            MaxRenderPixels = Number(json, "renderPixels") ?? limits.MaxRenderPixels,
            MaxResultTokens = (int)(Number(json, "resultTokens") ?? limits.MaxResultTokens),
            CallTimeout = Number(json, "callTimeoutSeconds") is { } call ? TimeSpan.FromSeconds(call) : limits.CallTimeout,
            DeckIdleTimeout = Number(json, "idleTimeoutSeconds") is { } idle ? TimeSpan.FromSeconds(idle) : limits.DeckIdleTimeout,
        };
    }

    private static HttpSettings ReadHttp(JsonElement json, HttpSettings http, string directory)
    {
        return http with
        {
            Bind = Text(json, "bind") ?? http.Bind,
            Port = (int)(Number(json, "port") ?? http.Port),
            Path = Text(json, "path") ?? http.Path,
            AllowedHosts = json.TryGetProperty("allowedHosts", out JsonElement hosts) ? Texts(hosts) : http.AllowedHosts,
            AllowedOrigins = json.TryGetProperty("allowedOrigins", out JsonElement origins) ? Texts(origins) : http.AllowedOrigins,
            Connections = (int)(Number(json, "connections") ?? http.Connections),
            ConcurrentCalls = (int)(Number(json, "concurrentCalls") ?? http.ConcurrentCalls),
            Subscriptions = (int)(Number(json, "subscriptions") ?? http.Subscriptions),
            Certificate = PathOf(json, "certificate", directory) ?? http.Certificate,
            CertificatePasswordFile = PathOf(json, "certificatePasswordFile", directory) ?? http.CertificatePasswordFile,
            TlsTerminatedByProxy = Flag(json, "tlsTerminatedByProxy") ?? http.TlsTerminatedByProxy,
            Authorization = json.TryGetProperty("authorization", out JsonElement authorization) ? ReadAuthorization(authorization, directory) : http.Authorization,
        };
    }

    private static AuthorizationSettings ReadAuthorization(JsonElement json, string directory)
    {
        var settings = new AuthorizationSettings(Text(json, "resource")!, Text(json, "issuer")!, PathOf(json, "keysFile", directory)!);
        return settings with
        {
            SubjectClaim = Text(json, "subjectClaim") ?? settings.SubjectClaim,
            ReadScope = Text(json, "readScope") ?? settings.ReadScope,
            WriteScope = Text(json, "writeScope") ?? settings.WriteScope,
            ExportScope = Text(json, "exportScope") ?? settings.ExportScope,
        };
    }

    private static string? Text(JsonElement json, string name)
    {
        return json.TryGetProperty(name, out JsonElement value) ? value.GetString() : null;
    }

    private static string? PathOf(JsonElement json, string name, string directory)
    {
        return Text(json, name) is { } path ? Path.GetFullPath(path, directory) : null;
    }

    private static bool? Flag(JsonElement json, string name)
    {
        return json.TryGetProperty(name, out JsonElement value) ? value.GetBoolean() : null;
    }

    // The schema has checked the range; a whole number can still be written as 1e3 or 5.0.
    private static long? Number(JsonElement json, string name)
    {
        return json.TryGetProperty(name, out JsonElement value) ? (long)value.GetDecimal() : null;
    }

    private static List<string> Texts(JsonElement array)
    {
        return [.. array.EnumerateArray().Select(static item => item.GetString()!)];
    }
}
