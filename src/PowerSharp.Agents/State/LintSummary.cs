// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Ai;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>
/// The lint findings of a deck for the state (FR-AGT-073). After a change it checks the slides that the change touched, and the deck with the rules that look at all
/// of it at once; the findings of the slide rules on the other slides stay. It is used by one thread at a time.
/// </summary>
/// <param name="maxFindings">The most findings that the state shows.</param>
/// <param name="clock">The clock for the time limit of a run.</param>
internal sealed class LintIndex(int maxFindings, TimeProvider clock)
{
    private readonly Dictionary<uint, LintEntry[]> _ofSlides = [];
    private readonly Dictionary<uint, LintCounts> _counts = [];
    private readonly HashSet<uint> _unchecked = [];
    private LintEntry[] _ofDeck = [];
    private bool _isDeckChecked = true;

    /// <summary>Gets the findings as the state has them.</summary>
    internal LintSummary Summary { get; private set; } = new(new LintCounts(0, 0, 0), false, []);

    /// <summary>Checks the deck after a change.</summary>
    /// <param name="deck">The deck, whose lock the caller has.</param>
    /// <param name="touched">The IDs of the slides to check, or <see langword="null"/> for all.</param>
    internal void Update(OpenDeck deck, HashSet<uint>? touched)
    {
        Presentation presentation = deck.Presentation;
        uint[] order = [.. presentation.Slides.Select(slide => slide.Id)];
        uint[] slides = touched is null ? order : [.. order.Where(touched.Contains)];

        // Two runs, so that no rule runs twice: the slide rules for the slides, and the deck rules for everything.
        var deckRules = new Dictionary<string, LintRuleSettings>(StringComparer.Ordinal);
        var noDeckRules = new Dictionary<string, LintRuleSettings>(StringComparer.Ordinal);
        foreach (LintRuleDescriptor rule in deck.Linter.Registry.Rules)
        {
            if (rule.Target == LintRuleTarget.Deck && rule.EnabledByDefault)
            {
                deckRules.Add(rule.Id, new LintRuleSettings { Enabled = true });
                noDeckRules.Add(rule.Id, new LintRuleSettings { Enabled = false });
            }
        }

        if (touched is null)
        {
            _ofSlides.Clear();
            _unchecked.Clear();
        }
        else if (_ofSlides.Count + _unchecked.Count > 0)
        {
            foreach (uint slide in _ofSlides.Keys.Concat(_unchecked).Except(order).ToArray())
            {
                _ = _ofSlides.Remove(slide);
                _ = _unchecked.Remove(slide);
            }
        }

        if (slides.Length > 0)
        {
            ElementRef[]? scope = slides.Length == order.Length ? null : [.. slides.Select(slide => new ElementRef(RefScope.Slide(slide)))];
            LintEntry[]? found = Run(deck, new LintOptions { Rules = noDeckRules, Scope = scope });
            foreach (uint slide in slides)
            {
                _ = _ofSlides.Remove(slide);
                _ = found is null ? _unchecked.Add(slide) : _unchecked.Remove(slide);
            }

            foreach (IGrouping<uint, LintEntry> group in (found ?? []).GroupBy(entry => entry.Ref.Scope.Id))
            {
                _ofSlides[group.Key] = [.. group];
            }
        }

        LintEntry[]? ofDeck = Run(deck, new LintOptions { Rules = deckRules, OnlyEnabledRules = true });
        _isDeckChecked = ofDeck is not null;
        _ofDeck = ofDeck ?? [];
        Summarize(order);
    }

    /// <summary>Gets the number of findings on a slide and its notes, or <see langword="null"/> when there are none.</summary>
    internal LintCounts? CountsOf(uint slide)
    {
        return _counts.GetValueOrDefault(slide);
    }

    private static bool IsOnSlide(LintEntry entry)
    {
        return entry.Ref.Scope.Kind is RefScopeKind.Slide or RefScopeKind.Notes;
    }

    // The text of the code and not the message of the finding, which can quote the deck.
    private static LintEntry ToEntry(LintFinding finding, LintRuleRegistry rules)
    {
        return new LintEntry(finding.RuleId, finding.Severity, finding.Ref, rules.TryGetRule(finding.RuleId, out LintRuleDescriptor? rule) ? rule.Info.MessageTemplate : finding.RuleId);
    }

    private LintEntry[]? Run(OpenDeck deck, LintOptions options)
    {
        try
        {
            LintReport report = deck.Linter.Lint(deck.Presentation, options with { Limits = deck.Limits, TimeProvider = clock });
            return [.. report.Findings.Select(finding => ToEntry(finding, deck.Linter.Registry))];
        }
        catch (PowerSharpException)
        {
            // A deck that takes too long to check is still a deck to work on. The summary says that something is missing.
            return null;
        }
    }

    private void Summarize(uint[] order)
    {
        // Findings on the deck come first, then slide by slide, as in a report.
        var all = new List<LintEntry>();
        ILookup<uint, LintEntry> deckOnSlides = _ofDeck.Where(IsOnSlide).ToLookup(entry => entry.Ref.Scope.Id);
        all.AddRange(_ofDeck.Where(entry => !IsOnSlide(entry)));
        _counts.Clear();
        foreach (uint slide in order)
        {
            int start = all.Count;
            all.AddRange(deckOnSlides[slide]);
            all.AddRange(_ofSlides.GetValueOrDefault(slide, []));
            if (all.Count > start)
            {
                _counts.Add(slide, Count(all, start));
            }
        }

        bool isIncomplete = _unchecked.Count > 0 || !_isDeckChecked;
        LintEntry[] top = [.. all.OrderByDescending(entry => entry.Severity).Take(maxFindings)];
        Summary = new LintSummary(Count(all, 0), top.Length < all.Count || isIncomplete, Array.AsReadOnly(top));
    }

    private static LintCounts Count(List<LintEntry> entries, int start)
    {
        int errors = 0;
        int warnings = 0;
        for (int i = start; i < entries.Count; i++)
        {
            errors += entries[i].Severity == DiagnosticSeverity.Error ? 1 : 0;
            warnings += entries[i].Severity == DiagnosticSeverity.Warning ? 1 : 0;
        }

        return new LintCounts(errors, warnings, entries.Count - start - errors - warnings);
    }
}
