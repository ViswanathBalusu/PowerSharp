// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Diagnostics;

/// <summary>
/// What the agent catalog <c>codes.json</c> says about one registered code (spec 05 FR-DIA-085, SR-DIA-004; spec 38 section 11): the
/// registry entry in the form an agent or a tool needs to explain a message and to act on it.
/// </summary>
/// <param name="Code">The code, for example <c>PSA3801</c>.</param>
/// <param name="Name">The PascalCase name of the code, unique within its kind.</param>
/// <param name="Kind">Whether the code is a diagnostic, an operation error or a lint rule.</param>
/// <param name="Chapter">The number of the spec chapter that owns the code.</param>
/// <param name="Severity">The default severity of a diagnostic or lint rule; <see langword="null"/> for an operation error.</param>
/// <param name="Category">The category of a diagnostic; <see langword="null"/> for an operation error and a lint rule.</param>
/// <param name="MessageTemplate">The message template with its <c>{name}</c> placeholders, as the registry holds it.</param>
/// <param name="Remediation">What was expected and how to fix it, in Markdown; empty while no text has been written for the code.</param>
/// <param name="IsRetired">Whether the code is retired: no longer raised, and never reused.</param>
/// <param name="HelpUrl">The address of the entry of the code in the human catalog.</param>
public sealed record CodeInfo(
    DiagnosticCode Code,
    string Name,
    DiagnosticCodeKind Kind,
    int Chapter,
    DiagnosticSeverity? Severity,
    DiagnosticCategory? Category,
    string MessageTemplate,
    string Remediation,
    bool IsRetired,
    string HelpUrl);

/// <summary>
/// Look-up of every registered <c>PS</c>, <c>PSA</c> and <c>PSL</c> code over the agent catalog that is embedded in the PowerSharp
/// assembly (spec 05 FR-DIA-089). The catalog is generated from <c>eng/diagnostics/registry.json</c> by the registry tool, read once
/// on first use with a source-generated JSON contract, and never changes while the process runs.
/// </summary>
/// <remarks>
/// The members are safe to use from any thread. A catalog that cannot be read (a damaged or missing resource) is a defect of the build, and
/// every member then throws <see cref="InvalidOperationException"/>.
/// </remarks>
public static class CodeCatalog
{
    /// <summary>The name of the manifest resource that holds <c>codes.json</c>; it lies next to the operation schemas of the agent interface.</summary>
    internal const string ResourceName = "PowerSharp.Agent.Schemas.codes.json";

    private static readonly Lazy<Loaded> s_loaded = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Gets the version of PowerSharp that the catalog was generated for.</summary>
    public static string PowerSharpVersion => s_loaded.Value.Version;

    /// <summary>Gets every registered code, retired ones included, in ordinal order of the code text.</summary>
    public static IReadOnlyList<CodeInfo> All => s_loaded.Value.Codes;

    /// <summary>Looks up a code.</summary>
    /// <param name="code">The code, for example the result of <see cref="DiagnosticCode.Parse(string)"/>.</param>
    /// <param name="info">The entry of the code, or <see langword="null"/> when the code is not registered (the empty code is never registered).</param>
    /// <returns><see langword="true"/> when the code is registered.</returns>
    public static bool TryGet(DiagnosticCode code, [NotNullWhen(true)] out CodeInfo? info)
    {
        if (code.IsDefault)
        {
            info = null;
            return false;
        }

        return s_loaded.Value.ByCode.TryGetValue(code, out info);
    }

    private static Loaded Load()
    {
        using Stream stream = typeof(CodeCatalog).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The agent catalog " + ResourceName + " is not embedded in the PowerSharp assembly.");
        CatalogFile file;
        try
        {
            file = JsonSerializer.Deserialize(stream, CodeCatalogJsonContext.Default.CatalogFile)
                ?? throw new InvalidOperationException("The agent catalog " + ResourceName + " is empty.");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("The agent catalog " + ResourceName + " is not valid: " + ex.Message, ex);
        }

        if (file.SchemaVersion != 1 || string.IsNullOrEmpty(file.PowerSharpVersion) || file.Codes is null)
        {
            throw new InvalidOperationException("The agent catalog " + ResourceName + " has an unsupported schema version or lacks members that SR-DIA-004 requires.");
        }

        var codes = new List<CodeInfo>(file.Codes.Count);
        var byCode = new Dictionary<DiagnosticCode, CodeInfo>(file.Codes.Count);
        foreach (CatalogEntry entry in file.Codes)
        {
            CodeInfo info = Convert(entry);
            if (!byCode.TryAdd(info.Code, info))
            {
                throw new InvalidOperationException("The agent catalog registers the code " + info.Code.Value + " twice.");
            }

            codes.Add(info);
        }

        return new Loaded(file.PowerSharpVersion, new ReadOnlyCollection<CodeInfo>(codes), byCode);
    }

    private static CodeInfo Convert(CatalogEntry entry)
    {
        if (!DiagnosticCode.TryParse(entry.Code, null, out DiagnosticCode code))
        {
            throw new InvalidOperationException("The agent catalog holds the malformed code " + (entry.Code ?? "(none)") + ".");
        }

        DiagnosticCodeKind kind = entry.Kind switch
        {
            "diagnostic" => DiagnosticCodeKind.Diagnostic,
            "operationError" => DiagnosticCodeKind.OperationError,
            "lintRule" => DiagnosticCodeKind.LintRule,
            _ => throw new InvalidOperationException("The agent catalog gives " + code.Value + " the unknown kind " + (entry.Kind ?? "(none)") + "."),
        };
        if (kind != code.Kind)
        {
            throw new InvalidOperationException("The agent catalog gives " + code.Value + " a kind that its prefix does not mean.");
        }

        DiagnosticSeverity? severity = entry.Severity switch
        {
            null => null,
            "info" => DiagnosticSeverity.Info,
            "warning" => DiagnosticSeverity.Warning,
            "error" => DiagnosticSeverity.Error,
            _ => throw new InvalidOperationException("The agent catalog gives " + code.Value + " the unknown severity " + entry.Severity + "."),
        };
        DiagnosticCategory? category = null;
        if (entry.Category is not null)
        {
            category = Enum.TryParse(entry.Category, ignoreCase: false, out DiagnosticCategory parsed) && Enum.IsDefined(parsed)
                ? parsed
                : throw new InvalidOperationException("The agent catalog gives " + code.Value + " the unknown category " + entry.Category + ".");
        }

        bool retired = entry.Status switch
        {
            "active" => false,
            "retired" => true,
            _ => throw new InvalidOperationException("The agent catalog gives " + code.Value + " the unknown status " + (entry.Status ?? "(none)") + "."),
        };
        if (entry.Name is null || entry.Message is null || entry.Remediation is null || entry.HelpUrl is null || entry.Chapter is null)
        {
            throw new InvalidOperationException("The agent catalog entry of " + code.Value + " lacks a member that SR-DIA-004 requires.");
        }

        return new CodeInfo(code, entry.Name, kind, entry.Chapter.Value, severity, category, entry.Message, entry.Remediation, retired, entry.HelpUrl);
    }

    private sealed record Loaded(string Version, ReadOnlyCollection<CodeInfo> Codes, Dictionary<DiagnosticCode, CodeInfo> ByCode);

    /// <summary>The members of <c>codes.json</c> (SR-DIA-004); members that a later schema version adds are ignored.</summary>
    internal sealed class CatalogFile
    {
        public int SchemaVersion { get; init; }

        public string? PowerSharpVersion { get; init; }

        public IReadOnlyList<CatalogEntry>? Codes { get; init; }
    }

    /// <summary>One object of the <c>codes</c> array of <c>codes.json</c>.</summary>
    internal sealed class CatalogEntry
    {
        public string? Code { get; init; }

        public string? Name { get; init; }

        public string? Kind { get; init; }

        public int? Chapter { get; init; }

        public string? Severity { get; init; }

        public string? Category { get; init; }

        public string? Message { get; init; }

        public string? Remediation { get; init; }

        public string? Status { get; init; }

        public string? HelpUrl { get; init; }
    }
}

/// <summary>The source-generated JSON contract of <c>codes.json</c>: reading needs no reflection, so it is safe for NativeAOT and trimming.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip)]
[JsonSerializable(typeof(CodeCatalog.CatalogFile))]
internal sealed partial class CodeCatalogJsonContext : JsonSerializerContext
{
}
