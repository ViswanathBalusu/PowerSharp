// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Vba.Risk.Rules;

namespace PowerSharp.Vba.Risk;

/// <summary>
/// The versioned table of macro-risk rules that drives <see cref="MacroScanner"/> (FR-VBA-169). Every rule has an identifier
/// (<c>VBAR001</c>…), a category, a severity and patterns; <c>docs/vba/macro-rules.md</c> documents the table, the pattern kinds and the
/// rules.
/// </summary>
/// <remarks>
/// <para>
/// The table is a heuristic aid. Its rules look for text patterns that macros use to start programs, reach the network or hide code; they
/// do not parse VBA, they can match harmless code and they miss what they do not list. A finding is not a malware verdict and an empty
/// list is not a clean bill of health (FR-VBA-167, FR-VBA-169).
/// </para>
/// <para>
/// <see cref="Version"/> changes whenever a release changes what the table reports: a rule is added or removed, or the patterns, the
/// category, the severity or the module kinds of a rule change. The same source text scanned with the same version always gives the same
/// findings (FR-VBA-203). Rule identifiers are never reused for another meaning.
/// </para>
/// </remarks>
public sealed class MacroRuleTable
{
    /// <summary>The version of <see cref="Default"/>.</summary>
    internal const int DefaultVersion = 1;

    private static readonly MacroRuleTable s_default = new(DefaultVersion, CreateDefaultRules());

    private readonly MacroRule[] _rules;

    internal MacroRuleTable(int version, IEnumerable<MacroRule> rules)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);
        ArgumentNullException.ThrowIfNull(rules);
        var sorted = new List<MacroRule>(rules);
        sorted.Sort(static (left, right) => left.Number.CompareTo(right.Number));
        for (int i = 1; i < sorted.Count; i++)
        {
            if (sorted[i].Number == sorted[i - 1].Number)
            {
                throw new ArgumentException("The rule table holds the rule identifier " + sorted[i].Id + " twice.", nameof(rules));
            }
        }

        Version = version;
        _rules = [.. sorted];
    }

    /// <summary>Gets the table that the library ships and <see cref="MacroScanner"/> uses unless it is given another one.</summary>
    public static MacroRuleTable Default => s_default;

    /// <summary>Gets the version of the table. It is part of every <see cref="MacroScanResult"/>.</summary>
    public int Version { get; }

    /// <summary>Gets the rules, ordered by identifier.</summary>
    public IReadOnlyList<MacroRule> Rules => _rules;

    /// <summary>Gets the rule with the identifier <paramref name="id"/>, or <see langword="null"/> when the table has none.</summary>
    /// <param name="id">The identifier, such as <c>VBAR001</c>.</param>
    /// <returns>The rule or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    public MacroRule? Find(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        foreach (MacroRule rule in _rules)
        {
            if (string.Equals(rule.Id, id, StringComparison.Ordinal))
            {
                return rule;
            }
        }

        return null;
    }

    // The capability rules of FR-VBA-161 to FR-VBA-166 (T33.08.02), one file per category under Rules/, documented in
    // docs/vba/macro-rules.md. Adding, removing or changing a rule changes DefaultVersion.
    private static List<MacroRule> CreateDefaultRules()
    {
        var rules = new List<MacroRule>();
        AutoExecRules.AddTo(rules);
        ShellAndProcessRules.AddTo(rules);
        NetworkAndDownloadRules.AddTo(rules);
        DynamicCodeAndEvasionRules.AddTo(rules);
        FileSystemAndRegistryRules.AddTo(rules);
        DeclareRules.AddTo(rules);
        return rules;
    }
}
