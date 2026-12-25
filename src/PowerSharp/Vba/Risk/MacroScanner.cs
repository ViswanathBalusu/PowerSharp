// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Vba.Modules;

namespace PowerSharp.Vba.Risk;

/// <summary>
/// Scans the source text of VBA modules with the rules of a <see cref="MacroRuleTable"/> and reports where they match (FR-VBA-160,
/// FR-VBA-167, FR-VBA-170). The scan is static: it reads the already decoded text of the modules and never executes, compiles,
/// instantiates or resolves anything.
/// </summary>
/// <remarks>
/// <para>
/// The scanner is a heuristic and says so (FR-VBA-167, FR-VBA-169): it is not a VBA parser, it does not know what a name refers to, and a
/// finding is neither proof of malice nor is a scan without findings a proof of safety. It reads a module line by line:
/// </para>
/// <list type="bullet">
/// <item><description>A comment (<c>'</c> or <c>Rem</c> at the start of a statement, also after code) is ignored; a <c>'</c> inside a string is not a comment.</description></item>
/// <item><description>Lines joined by the continuation character (<c> _</c>) are one statement; a finding reports the line where its match starts.</description></item>
/// <item><description>The inside of a string literal is not code: a word in a string is never matched as a word. Rules that look at a literal, such as the ProgID of <c>CreateObject</c>, read it explicitly.</description></item>
/// <item><description>A rule reports at most once per statement; the findings come in a deterministic order (module order, line, rule order).</description></item>
/// </list>
/// <para>
/// The text of a module is bounded by the module source limit (32 MiB, FR-VBA-180); a longer text is a
/// <c>ResourceLimitExceededException</c>. A scan stops at <see cref="MaxFindings"/> findings and sets
/// <see cref="MacroScanResult.IsTruncated"/>. The text in a finding is untrusted data (FR-VBA-183).
/// </para>
/// </remarks>
public static class MacroScanner
{
    /// <summary>The most findings that one scan returns.</summary>
    public const int MaxFindings = 10_000;

    /// <summary>The most characters that <see cref="MacroFinding.MatchedText"/> and <see cref="MacroFinding.Detail"/> hold; longer text is cut.</summary>
    public const int MaxMatchedTextLength = 256;

    /// <summary>The most physical lines that are joined into one statement; a statement of more lines is split after this many.</summary>
    internal const int MaxContinuationLines = 1_000;

    /// <summary>Scans every module of <paramref name="project"/>.</summary>
    /// <param name="project">The project whose module sources are scanned.</param>
    /// <param name="ruleTable">The rules to apply, or <see langword="null"/> for <see cref="MacroRuleTable.Default"/>.</param>
    /// <param name="cancellationToken">The cancellation token, honoured once per module and every 1,024 lines.</param>
    /// <returns>The findings and what was scanned.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The source of a module is longer than the module source limit (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The scan was cancelled.</exception>
    public static MacroScanResult Scan(VbaProject project, MacroRuleTable? ruleTable = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        MacroRuleTable table = ruleTable ?? MacroRuleTable.Default;
        var state = new ScanState();
        foreach (VbaModule module in project.Modules)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (state.IsTruncated)
            {
                break;
            }

            ScanModule(module.Name, module.Kind, module.SourceCode, table, state, cancellationToken);
        }

        return state.ToResult(table);
    }

    /// <summary>Scans one source text as a module; the tests use it to scan text that no project holds.</summary>
    /// <param name="moduleName">The module name that the findings carry.</param>
    /// <param name="kind">The module kind, which selects the rules that apply.</param>
    /// <param name="source">The source text, with any line endings.</param>
    /// <param name="ruleTable">The rules to apply.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The findings and what was scanned.</returns>
    internal static MacroScanResult ScanSource(
        string moduleName,
        VbaModuleKind kind,
        string source,
        MacroRuleTable ruleTable,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(moduleName);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(ruleTable);
        var state = new ScanState();
        ScanModule(moduleName, kind, source, ruleTable, state, cancellationToken);
        return state.ToResult(ruleTable);
    }

    private static void ScanModule(
        string moduleName,
        VbaModuleKind kind,
        string source,
        MacroRuleTable table,
        ScanState state,
        CancellationToken cancellationToken)
    {
        if (source.Length > VbaLimits.MaxModuleSourceBytes)
        {
            var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);
            reporter.ThrowLimitExceeded(
                new LimitId(VbaLimits.ModuleSourceBytesName),
                VbaLimits.MaxModuleSourceBytes,
                source.Length,
                new DiagnosticLocation(PartName: "VBA/" + moduleName));
        }

        state.ModulesScanned++;
        MacroCandidates candidates = state.CandidatesFor(table, kind);
        if (candidates.Rules.Count == 0)
        {
            return;
        }

        MacroLogicalLine line = state.Line;
        line.Reset();
        int position = 0;
        int lineNumber = 0;
        bool continued = false;
        int statementStart = 0;
        var remarks = new MacroTextCursor(source, MacroCandidates.Remark);
        var words = new MacroTextCursor(source, candidates.Words);
        var procedures = new MacroTextCursor(source, MacroCandidates.Procedures);
        while (position < source.Length)
        {
            int lineStart = position;
            int lineBreak = source.AsSpan(position).IndexOfAny('\r', '\n');
            int lineEnd = lineBreak < 0 ? source.Length : position + lineBreak;
            position = lineEnd;
            if (position < source.Length)
            {
                position += source[position] == '\r' && position + 1 < source.Length && source[position + 1] == '\n' ? 2 : 1;
            }

            lineNumber++;
            if ((lineNumber & 1023) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            ReadOnlySpan<char> physical = source.AsSpan(lineStart, lineEnd - lineStart);
            int codeLength = remarks.IsIn(lineStart, lineEnd) || physical.Contains('\'') ? MacroText.CodeLength(physical, !continued) : physical.Length;
            bool continues = MacroText.Continues(physical[..codeLength], out int trimmedLength);
            if (!continued)
            {
                statementStart = lineStart;
            }

            line.Add(source, lineStart, continues ? trimmedLength : codeLength, lineNumber);
            if (continues && line.PhysicalLines < MaxContinuationLines && position < source.Length)
            {
                continued = true;
                continue;
            }

            continued = false;
            ScanStatement(moduleName, candidates.Rules, line, words.IsIn(statementStart, lineEnd), procedures.IsIn(statementStart, lineEnd), state);
            line.Reset();
            if (state.IsTruncated)
            {
                return;
            }
        }
    }

    private static void ScanStatement(string moduleName, IReadOnlyList<MacroRule> rules, MacroLogicalLine line, bool hasWord, bool hasProcedure, ScanState state)
    {
        if (line.IsBlank)
        {
            return;
        }

        line.Prepare();
        bool hasLiteral = line.Literals.Count > 0;
        if (!hasWord && !hasProcedure && !hasLiteral)
        {
            return;
        }

        List<PendingMatch> pending = state.Pending;
        pending.Clear();
        for (int ruleIndex = 0; ruleIndex < rules.Count; ruleIndex++)
        {
            MacroRule rule = rules[ruleIndex];
            bool found = false;
            MacroMatch best = default;
            foreach (MacroPattern pattern in rule.Patterns)
            {
                bool isCandidate = pattern.Kind switch
                {
                    MacroPatternKind.ProgId or MacroPatternKind.Base64Literal => hasLiteral,
                    MacroPatternKind.Procedure or MacroPatternKind.Declare => hasProcedure,
                    _ => hasWord,
                };
                if (isCandidate && MacroPatternMatcher.TryMatch(pattern, line, out MacroMatch match) && (!found || match.Start < best.Start))
                {
                    best = match;
                    found = true;
                }
            }

            if (found)
            {
                pending.Add(new PendingMatch(rule, ruleIndex, best));
            }
        }

        // The order of a statement's findings is the order of their position, then of the rule table: a total order, so the same text
        // always gives the same list.
        pending.Sort(static (left, right) =>
        {
            int byStart = left.Match.Start.CompareTo(right.Match.Start);
            return byStart != 0 ? byStart : left.RuleIndex.CompareTo(right.RuleIndex);
        });

        foreach (PendingMatch item in pending)
        {
            if (state.Findings.Count >= MaxFindings)
            {
                state.IsTruncated = true;
                return;
            }

            ReadOnlySpan<char> text = line.Text.Slice(item.Match.Start, Math.Min(item.Match.Length, MaxMatchedTextLength));
            string? detail = item.Match.Detail;
            if (detail is not null && detail.Length > MaxMatchedTextLength)
            {
                detail = detail[..MaxMatchedTextLength];
            }

            state.Findings.Add(new MacroFinding(item.Rule, moduleName, line.LineAt(item.Match.Start), text.ToString(), detail));
        }
    }

    private readonly record struct PendingMatch(MacroRule Rule, int RuleIndex, MacroMatch Match);

    private sealed class ScanState
    {
        private readonly Dictionary<VbaModuleKind, MacroCandidates> _candidates = [];

        internal MacroLogicalLine Line { get; } = new();

        internal List<PendingMatch> Pending { get; } = [];

        internal List<MacroFinding> Findings { get; } = [];

        internal int ModulesScanned { get; set; }

        internal bool IsTruncated { get; set; }

        internal MacroCandidates CandidatesFor(MacroRuleTable table, VbaModuleKind kind)
        {
            if (!_candidates.TryGetValue(kind, out MacroCandidates? candidates))
            {
                var rules = new List<MacroRule>();
                foreach (MacroRule rule in table.Rules)
                {
                    if (rule.AppliesTo(kind))
                    {
                        rules.Add(rule);
                    }
                }

                candidates = new MacroCandidates(rules);
                _candidates.Add(kind, candidates);
            }

            return candidates;
        }

        internal MacroScanResult ToResult(MacroRuleTable table)
        {
            return new MacroScanResult([.. Findings], table.Version, ModulesScanned, IsTruncated);
        }
    }
}
