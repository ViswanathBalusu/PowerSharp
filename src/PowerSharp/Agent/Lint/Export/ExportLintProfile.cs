// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// A profile of <see cref="LintOptions.Profile"/>: <c>export:&lt;format&gt;</c>, for PDF with a compliance after another colon, such as <c>export:pdf:pdfa-2b</c> (spec 27 section 12.5,
/// FR-PDF-488). It says which rules of the export preflight run and which generic rules become errors.
/// </summary>
internal sealed class ExportLintProfile
{
    private const string Prefix = "export:";

    // The three rules of every format that shows slides as pages with links.
    private static readonly string[] s_shared = ["PSL2703", "PSL2704", "PSL2709"];

    private static readonly FrozenDictionary<string, string[]> s_formats = new Dictionary<string, string[]>
    {
        ["pdf"] = ["PSL2701", .. s_shared, "PSL2705"],
        ["xps"] = ["PSL2701", .. s_shared, "PSL2801"],
        ["svg"] = ["PSL2701", .. s_shared, "PSL2901", "PSL2902"],
        ["emf"] = ["PSL2701", .. s_shared, "PSL2903"],
        ["html"] = [.. s_shared, "PSL3003", "PSL3006"],
        ["html5"] = [.. s_shared, "PSL3001", "PSL3002", "PSL3003", "PSL3006"],
        ["markdown"] = [.. s_shared, "PSL3004"],
        ["gif"] = [.. s_shared, "PSL3002", "PSL3005"],
        ["frames"] = ["PSL3002"],
        ["png"] = [],
        ["jpeg"] = [],
        ["tiff"] = [],
        ["xaml"] = [],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenSet<string> s_compliance = new[]
    {
        "pdf-1.4", "pdf-1.5", "pdf-1.6", "pdf-1.7", "pdf-2.0", "pdfa-1a", "pdfa-1b", "pdfa-2a", "pdfa-2b", "pdfa-2u", "pdfa-3a", "pdfa-3b", "pdfa-3u", "pdfa-4", "pdfa-4f", "pdfa-4e", "pdfua-1", "pdfua-2",
        "wtpdf-accessibility", "wtpdf-reuse",
    }.ToFrozenSet(StringComparer.Ordinal);

    // An export with one of these profiles needs what the rules look for (spec 27 section 12.5).
    private static readonly string[] s_raised = ["PSL3801", "PSL3810", "PSL3812"];

    // The rules that only a profile runs: every other lint run would report what an export that nobody asked for does.
    private static readonly FrozenSet<string> s_all = s_formats.Values.SelectMany(static rules => rules).Concat(["PSL2702", "PSL2706", "PSL2707", "PSL2708"]).ToFrozenSet(StringComparer.Ordinal);

    private readonly HashSet<string> _rules;

    private ExportLintProfile(string format, string[] tokens)
    {
        Format = format;
        _rules = [.. s_formats[format]];
        string? archive = Array.Find(tokens, static token => token.StartsWith("pdfa-", StringComparison.Ordinal));
        if (archive is not null)
        {
            // PDF/A-3 takes any embedded file, and of PDF/A-4 the levels f and e.
            IsWithoutEmbeddedFiles = !archive.StartsWith("pdfa-3", StringComparison.Ordinal) && archive is not ("pdfa-4f" or "pdfa-4e");
            IsWithoutTransparency = archive.StartsWith("pdfa-1", StringComparison.Ordinal);
        }

        IsAccessible = Array.Exists(tokens, static token => token is "pdfa-1a" or "pdfa-2a" or "pdfa-3a" || token.StartsWith("pdfua-", StringComparison.Ordinal) || token.StartsWith("wtpdf-", StringComparison.Ordinal));
        if (IsWithoutTransparency)
        {
            _ = _rules.Add("PSL2702");
        }

        if (IsWithoutEmbeddedFiles)
        {
            _ = _rules.Add("PSL2708");
        }

        if (IsAccessible)
        {
            _rules.UnionWith(["PSL2706", "PSL2707", .. s_raised]);
        }
    }

    /// <summary>Gets the names of the formats.</summary>
    public static IEnumerable<string> Formats => s_formats.Keys.Order(StringComparer.Ordinal);

    /// <summary>Gets the name of the format, as in an export request.</summary>
    public string Format { get; }

    /// <summary>Gets a value indicating whether the file needs a language, a title, alternative texts and a structure.</summary>
    public bool IsAccessible { get; }

    /// <summary>Gets a value indicating whether the format forbids transparency, as PDF/A-1 does.</summary>
    public bool IsWithoutTransparency { get; }

    /// <summary>Gets a value indicating whether the format forbids embedded files.</summary>
    public bool IsWithoutEmbeddedFiles { get; }

    /// <summary>Gets the rules that the profile runs, in the order of their codes.</summary>
    public IReadOnlyList<string> Rules => [.. _rules.Order(StringComparer.Ordinal)];

    /// <summary>Tells whether a rule belongs to the export preflight, so that it runs only when a profile names it.</summary>
    /// <param name="ruleId">The code of the rule.</param>
    public static bool IsExportRule(string ruleId)
    {
        return s_all.Contains(ruleId);
    }

    /// <summary>Reads a profile.</summary>
    /// <param name="text">The text.</param>
    /// <param name="profile">The profile.</param>
    /// <returns><see langword="true"/> when the text is a profile.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out ExportLintProfile? profile)
    {
        profile = null;
        if (text is null || !text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        string[] parts = text[Prefix.Length..].Split(':');
        if (parts.Length > 2 || !s_formats.ContainsKey(parts[0]))
        {
            return false;
        }

        string[] tokens = parts.Length == 1 ? [] : [.. parts[1].Split('+').Select(static token => token.Trim().ToLowerInvariant())];
        if (tokens.Length > 0 && (parts[0] != "pdf" || !Array.TrueForAll(tokens, s_compliance.Contains)))
        {
            return false;
        }

        profile = new ExportLintProfile(parts[0], tokens);
        return true;
    }

    /// <summary>Tells whether the profile runs a rule.</summary>
    /// <param name="ruleId">The code of the rule.</param>
    public bool Runs(string ruleId)
    {
        return _rules.Contains(ruleId);
    }

    /// <summary>Tells whether the findings of a rule are errors under the profile, whatever the registry says.</summary>
    /// <param name="ruleId">The code of the rule.</param>
    public bool Raises(string ruleId)
    {
        return IsAccessible && Array.IndexOf(s_raised, ruleId) >= 0;
    }
}
