// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>One run of <see cref="DeckLinter"/> over a presentation.</summary>
internal sealed class LintRun
{
    private readonly LintRuleRegistry _registry;
    private readonly RefResolver _resolver;
    private readonly Presentation _presentation;
    private readonly LintOptions _options;
    private readonly OperationScope _operation;
    private readonly CancellationCheckpoint _checkpoint;
    private readonly RefScopeSet? _scope;
    private readonly List<LintNote> _notes = [];
    private readonly Dictionary<string, object> _shared = new(StringComparer.Ordinal);

    internal LintRun(LintRuleRegistry registry, RefResolver resolver, Presentation presentation, LintOptions options, OperationScope operation)
    {
        _registry = registry;
        _resolver = resolver;
        _presentation = presentation;
        _options = options;
        _operation = operation;
        _checkpoint = operation.CreateCheckpoint();
        _scope = options.Scope is { Count: > 0 } scope ? new RefScopeSet(presentation, scope) : null;
    }

    /// <summary>Runs the rules.</summary>
    /// <returns>The report.</returns>
    internal LintReport Execute()
    {
        List<ActiveRule> rules = SelectRules();
        _checkpoint.Check();
        CheckScope();
        long version = _presentation.Version;
        Slide[] slides = [.. _presentation.Slides];
        foreach (ActiveRule rule in rules)
        {
            if (rule.Descriptor.Target == LintRuleTarget.Deck)
            {
                Invoke(rule, null, ElementRef.Deck);
            }
        }

        foreach (Slide slide in slides)
        {
            var reference = new ElementRef(RefScope.Slide(slide.Id));
            if (_scope is not null && !_scope.Touches(reference))
            {
                continue;
            }

            foreach (ActiveRule rule in rules)
            {
                if (rule.Descriptor.Target == LintRuleTarget.Slide)
                {
                    Invoke(rule, slide, reference);
                }
            }
        }

        var findings = new List<LintFinding>();
        foreach (ActiveRule rule in rules)
        {
            findings.AddRange(rule.Findings);
            AddNotes(rule);
        }

        var order = new LintFindingOrder(slides);
        _notes.Sort((left, right) => CompareNotes(order, left, right));
        return new LintReport(version, _registry.IsLayoutAvailable, order.Sort(findings), [.. _notes]);
    }

    private static int CompareNotes(LintFindingOrder order, LintNote left, LintNote right)
    {
        int result = left.Kind.CompareTo(right.Kind);
        if (result == 0)
        {
            result = string.CompareOrdinal(left.RuleId, right.RuleId);
        }

        return result != 0 || left.Ref is null || right.Ref is null ? result : order.Compare(left.Ref, right.Ref);
    }

    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static LintValue[] ThresholdsOf(LintRuleDescriptor descriptor, LintRuleSettings? settings)
    {
        var values = new LintValue[descriptor.Thresholds.Count];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = new LintValue(descriptor.Thresholds[i].Name, descriptor.Thresholds[i].DefaultValue);
        }

        if (settings is null)
        {
            return values;
        }

        foreach ((string name, double value) in settings.Thresholds)
        {
            int index = descriptor.IndexOfThreshold(name);
            if (index < 0)
            {
                string known = values.Length == 0 ? "it has none" : "it has " + string.Join(", ", Array.ConvertAll(values, static item => item.Name));
                throw new ArgumentException("The rule " + descriptor.Id + " has no threshold '" + MessageText.Sanitize(name) + "'; " + known + ".");
            }

            LintThreshold threshold = descriptor.Thresholds[index];
            if (!(value >= threshold.Minimum && value <= threshold.Maximum))
            {
                throw new ArgumentException(
                    FormattableString.Invariant($"The threshold '{name}' of the rule {descriptor.Id} must be from {threshold.Minimum} to {threshold.Maximum}, but is {value}."));
            }

            values[index] = new LintValue(name, value);
        }

        return values;
    }

    // The rules to run, in ordinal order of their codes, with the settings of the options applied.
    private List<ActiveRule> SelectRules()
    {
        foreach ((string id, LintRuleSettings settings) in _options.Rules)
        {
            if (settings.Enabled != false && !_registry.TryGetRule(id, out _))
            {
                _notes.Add(
                    new LintNote(
                        LintNoteKind.RuleNotRegistered,
                        id,
                        null,
                        "The options configure the rule " + id + ", which no registered module contributes, so it did not run. Check the code, or register the module that has the rule."));
            }
        }

        _ = ExportLintProfile.TryParse(_options.Profile, out ExportLintProfile? profile);
        foreach (string id in profile?.Rules ?? [])
        {
            if (!_options.Rules.ContainsKey(id) && !_registry.TryGetRule(id, out _))
            {
                _notes.Add(
                    new LintNote(
                        LintNoteKind.RuleNotRegistered,
                        id,
                        null,
                        "The profile has the rule " + id + ", which no registered module contributes, so it did not run. A dry run of the export has the rules of its format."));
            }
        }

        var rules = new List<ActiveRule>();
        foreach ((ILintRule rule, LintRuleDescriptor descriptor) in _registry.Entries)
        {
            LintRuleSettings? settings = _options.Rules.GetValueOrDefault(descriptor.Id);

            // Checked even when the rule does not run, so that a mistake in the options does not depend on what else they say.
            LintValue[] thresholds = ThresholdsOf(descriptor, settings);
            bool isOfProfile = profile?.Runs(descriptor.Id) == true;
            bool isEnabled = settings?.Enabled ?? (isOfProfile || (descriptor.EnabledByDefault && !_options.OnlyEnabledRules));
            if (!isEnabled || (!isOfProfile && ExportLintProfile.IsExportRule(descriptor.Id)))
            {
                continue;
            }

            if (descriptor.RequiresLayout && !_registry.IsLayoutAvailable)
            {
                _notes.Add(
                    new LintNote(
                        LintNoteKind.LayoutUnavailable,
                        descriptor.Id,
                        null,
                        "The rule " + descriptor.Id + " needs layout measurements, which no registered module provides, so it did not run. Register the lint module of "
                            + "PowerSharp.Rendering with a measurement service."));
                continue;
            }

            rules.Add(new ActiveRule(rule, descriptor, settings?.Severity ?? (profile?.Raises(descriptor.Id) == true ? DiagnosticSeverity.Error : descriptor.DefaultSeverity), thresholds.AsReadOnly()));
        }

        return rules;
    }

    private void CheckScope()
    {
        var seen = new HashSet<ElementRef>();
        foreach (ElementRef reference in _options.Scope ?? [])
        {
            ElementRef target = reference.WithRange(null);
            if (seen.Add(target) && FindProblem(target) is { } problem)
            {
                _notes.Add(
                    new LintNote(
                        LintNoteKind.ScopeNotFound,
                        null,
                        target,
                        "The scope ref " + target.ToString() + " addresses nothing in the presentation, so nothing was checked for it. " + problem));
            }
        }
    }

    // Why a scope ref addresses nothing, or null when it addresses something or the resolver cannot tell: the resolver answers
    // NotSupported for sections, notes, images and themes, of which the scope set finds the sections.
    private string? FindProblem(ElementRef target)
    {
        if (_resolver.TryResolve(_presentation, target, out _, out RefError? error))
        {
            return null;
        }

        if (error.Reason != RefErrorReason.NotSupported)
        {
            return error.Message;
        }

        return target.Scope.Kind == RefScopeKind.Section && !HasSection(target.Scope.Id) ? "The deck has no section with that number." : null;
    }

    private bool HasSection(uint refNumber)
    {
        if (_presentation.SectionsOrNull is not { } sections)
        {
            return false;
        }

        foreach (Section section in sections)
        {
            if ((uint)section.RefNumber == refNumber)
            {
                return true;
            }
        }

        return false;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A rule that fails is noted in the report and must not take the other rules down.")]
    private void Invoke(ActiveRule rule, Slide? slide, ElementRef reference)
    {
        _checkpoint.Check();
        var context = new LintContext(rule, _presentation, slide, _options, _scope, _shared, _operation.Cancellation);
        long version = _presentation.Version;
        Exception? failure = null;
        try
        {
            rule.Rule.Check(context);
        }
        catch (Exception exception)
        {
            // Cancellation and an exceeded time limit end the run, whatever the rule made of them.
            _checkpoint.Check();
            failure = exception;
        }

        context.Close();
        if (failure is not null || _presentation.Version != version)
        {
            rule.Fail(reference, failure);
            return;
        }

        rule.Findings.AddRange(context.Findings);
        rule.Dropped += context.Dropped;
    }

    private void AddNotes(ActiveRule rule)
    {
        string id = rule.Descriptor.Id;
        if (rule.FirstFailure is { } first)
        {
            string where = first.Scope.Kind == RefScopeKind.Deck ? "the deck" : first.ToString();
            if (rule.Failures > 1)
            {
                where = Number(rule.Failures) + " slides, first on " + where + ",";
            }

            string why = rule.Exception is { } exception ? " with " + exception.GetType().Name : " because the presentation changed while the rule ran";
            _notes.Add(
                new LintNote(
                    LintNoteKind.RuleFailed,
                    id,
                    first,
                    "The rule " + id + " failed on " + where + why + "; the report has no findings of the rule there. This is a defect of the rule, not of the deck.",
                    rule.Exception));
        }

        if (rule.Dropped > 0)
        {
            _notes.Add(
                new LintNote(
                    LintNoteKind.FindingsTruncated,
                    id,
                    null,
                    "The rule " + id + " reported " + Number(rule.Findings.Count + rule.Dropped) + " findings; the report has the first " + Number(rule.Findings.Count)
                        + ". Fix those first, restrict LintOptions.Scope, or raise LintOptions.MaxFindingsPerRule."));
        }
    }

    /// <summary>A rule of the run with its settings applied, and what it has reported so far.</summary>
    internal sealed class ActiveRule(ILintRule rule, LintRuleDescriptor descriptor, DiagnosticSeverity severity, IReadOnlyList<LintValue> thresholds)
    {
        internal ILintRule Rule { get; } = rule;

        internal LintRuleDescriptor Descriptor { get; } = descriptor;

        internal DiagnosticSeverity Severity { get; } = severity;

        internal IReadOnlyList<LintValue> Thresholds { get; } = thresholds;

        internal List<LintFinding> Findings { get; } = [];

        internal long Dropped { get; set; }

        internal int Failures { get; private set; }

        internal ElementRef? FirstFailure { get; private set; }

        internal Exception? Exception { get; private set; }

        internal void Fail(ElementRef reference, Exception? exception)
        {
            Failures++;
            if (FirstFailure is null)
            {
                FirstFailure = reference;
                Exception = exception;
            }
        }
    }
}
