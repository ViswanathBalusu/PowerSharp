// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace PowerSharp.Mcp.Tool;

/// <summary>
/// What <c>--print-config</c> writes: the version, the settings in the form of the configuration file, and every setting that weakens the protection (threat model gap G-21, D-148).
/// A secret is never in it, only where it comes from.
/// </summary>
internal static class ConfigurationReport
{
    /// <summary>Writes the report.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="server">The checked settings.</param>
    /// <param name="host">The process.</param>
    /// <param name="version">The version of the program.</param>
    internal static string Write(ToolSettings settings, ToolServer server, ToolHost host, string version)
    {
        var buffer = new ArrayBufferWriter<byte>();

        // For a person and for files; nothing of it goes into a page.
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteString("version", version);
            writer.WriteStartObject("configuration");
            WriteSettings(writer, settings, server.Roots);
            writer.WriteEndObject();
            if (settings is { Transport: TransportKind.Http, Http.Certificate: not null })
            {
                string source = host.Variable(ToolServer.PasswordVariable) is { Length: > 0 } ? "environment" : settings.Http.CertificatePasswordFile is null ? "none" : "file";
                writer.WriteString("certificatePasswordFrom", source);
            }

            writer.WriteStartArray("weakened");
            foreach ((string setting, string meaning) in Weakened(settings, server, host))
            {
                writer.WriteStartObject();
                writer.WriteString("setting", setting);
                writer.WriteString("meaning", meaning);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Gives the settings that weaken the protection, with what they mean.</summary>
    internal static IEnumerable<(string Setting, string Meaning)> Weakened(ToolSettings settings, ToolServer server, ToolHost host)
    {
        foreach (string root in server.Roots)
        {
            if (HasHome(root, host.HomeDirectory))
            {
                yield return ("allowedRoots", "'" + root + "' has the home directory in it: clients can read every presentation there and write files.");
            }
        }

        if (settings.Approval == ApprovalMode.Allow)
        {
            yield return ("approval", "Destructive calls go on, and files are replaced, when the client cannot ask a person.");
        }

        if (settings.AllowOverwrite)
        {
            yield return ("allowOverwrite", "Files are replaced when the client cannot ask a person.");
        }

        if (settings.AcceptLegacyClients)
        {
            yield return ("acceptLegacyClients", "Clients of revision 2025-11-25 and earlier are served. They cannot ask a person for an approval of the server.");
        }

        if (settings.Preset != LimitsPreset.Untrusted)
        {
            yield return ("limits.preset", "The limits for the content of files are not those for files from strangers.");
        }

        if (settings.Transport == TransportKind.Http)
        {
            if (settings.Http.Authorization is null)
            {
                yield return ("http.authorization", "It is not set: every program and every user of this computer can use the server.");
            }

            if (settings.Http.TlsTerminatedByProxy)
            {
                yield return ("http.tlsTerminatedByProxy", "The server speaks plain HTTP and trusts that only the proxy can reach it.");
            }
        }
    }

    /// <summary>Gets whether a directory is the home directory or one above it.</summary>
    internal static bool HasHome(string root, string home)
    {
        if (home.Length == 0)
        {
            return false;
        }

        string relative = Path.GetRelativePath(root, home);
        return relative == "." || (relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) && !Path.IsPathRooted(relative));
    }

    private static void WriteSettings(Utf8JsonWriter writer, ToolSettings settings, IReadOnlyList<string> roots)
    {
        writer.WriteString("transport", Names.Of(settings.Transport));
        WriteTexts(writer, "allowedRoots", roots);
        writer.WriteString("approval", Names.Of(settings.Approval));
        writer.WriteBoolean("allowOverwrite", settings.AllowOverwrite);
        writer.WriteBoolean("acceptLegacyClients", settings.AcceptLegacyClients);
        WriteText(writer, "auditLog", settings.AuditLog);
        writer.WriteStartObject("limits");
        writer.WriteString("preset", Names.Of(settings.Preset));
        writer.WriteNumber("openDecks", settings.Limits.MaxOpenDecks);
        writer.WriteNumber("fileBytes", settings.Limits.MaxFileBytes);
        writer.WriteNumber("renderPixels", settings.Limits.MaxRenderPixels);
        writer.WriteNumber("resultTokens", settings.Limits.MaxResultTokens);
        writer.WriteNumber("callTimeoutSeconds", (long)settings.Limits.CallTimeout.TotalSeconds);
        writer.WriteNumber("idleTimeoutSeconds", (long)settings.Limits.DeckIdleTimeout.TotalSeconds);
        writer.WriteEndObject();
        if (settings.Transport != TransportKind.Http)
        {
            return;
        }

        HttpSettings http = settings.Http;
        writer.WriteStartObject("http");
        writer.WriteString("bind", http.Bind);
        writer.WriteNumber("port", http.Port);
        writer.WriteString("path", http.Path);
        WriteTexts(writer, "allowedHosts", http.AllowedHosts);
        WriteTexts(writer, "allowedOrigins", http.AllowedOrigins);
        writer.WriteNumber("connections", http.Connections);
        writer.WriteNumber("concurrentCalls", http.ConcurrentCalls);
        writer.WriteNumber("subscriptions", http.Subscriptions);
        WriteText(writer, "certificate", http.Certificate);
        WriteText(writer, "certificatePasswordFile", http.CertificatePasswordFile);
        writer.WriteBoolean("tlsTerminatedByProxy", http.TlsTerminatedByProxy);
        if (http.Authorization is { } authorization)
        {
            writer.WriteStartObject("authorization");
            writer.WriteString("resource", authorization.Resource);
            writer.WriteString("issuer", authorization.Issuer);
            writer.WriteString("keysFile", authorization.KeysFile);
            writer.WriteString("subjectClaim", authorization.SubjectClaim);
            writer.WriteString("readScope", authorization.ReadScope);
            writer.WriteString("writeScope", authorization.WriteScope);
            writer.WriteString("exportScope", authorization.ExportScope);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static void WriteText(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }

    private static void WriteTexts(Utf8JsonWriter writer, string name, IReadOnlyList<string> values)
    {
        writer.WriteStartArray(name);
        foreach (string value in values)
        {
            writer.WriteStringValue(value);
        }

        writer.WriteEndArray();
    }
}
