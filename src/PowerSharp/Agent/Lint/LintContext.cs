// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// What a lint rule sees in one call of <see cref="ILintRule.Check"/>: the presentation, the slide for a slide rule, the options and the
/// thresholds in effect; and where it reports findings.
/// </summary>
public sealed class LintContext
{
    private readonly LintRun.ActiveRule _rule;
    private readonly RefScopeSet? _scope;
    private readonly Slide? _slide;
    private readonly Dictionary<string, object> _shared;
    private readonly int _capacity;
    private readonly List<LintFinding> _findings = [];
    private bool _isClosed;

    internal LintContext(
        LintRun.ActiveRule rule,
        Presentation presentation,
        Slide? slide,
        LintOptions options,
        RefScopeSet? scope,
        Dictionary<string, object> shared,
        CancellationToken cancellationToken)
    {
        _rule = rule;
        _scope = scope;
        _slide = slide;
        _shared = shared;
        _capacity = options.MaxFindingsPerRule - rule.Findings.Count;
        Presentation = presentation;
        Options = options;
        CancellationToken = cancellationToken;
    }

    /// <summary>Gets the presentation. A rule only reads it.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the slide to check.</summary>
    /// <exception cref="InvalidOperationException">The rule is a <see cref="LintRuleTarget.Deck"/> rule, which has no slide.</exception>
    public Slide Slide => _slide
        ?? throw new InvalidOperationException("The rule " + _rule.Descriptor.Id + " runs on the deck and has no slide; go through Presentation.Slides.");

    /// <summary>Gets the options of the run.</summary>
    public LintOptions Options { get; }

    /// <summary>Gets the token that a long loop of the rule checks: it is cancelled when the caller cancels or the time limit of the run passes.</summary>
    public CancellationToken CancellationToken { get; }

    /// <summary>Gets the findings of this call that are kept.</summary>
    internal IReadOnlyList<LintFinding> Findings => _findings;

    /// <summary>Gets the number of findings of this call beyond the limit.</summary>
    internal long Dropped { get; private set; }

    /// <summary>Returns the value in effect of a threshold of the rule: its default or the override of the options.</summary>
    /// <param name="name">The name of a threshold that the rule's descriptor declares.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The rule does not declare the threshold.</exception>
    public double GetThreshold(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int index = _rule.Descriptor.IndexOfThreshold(name);
        return index >= 0
            ? _rule.Thresholds[index].Number.GetValueOrDefault()
            : throw new ArgumentException("The rule " + _rule.Descriptor.Id + " declares no threshold '" + MessageText.Sanitize(name) + "'.", nameof(name));
    }

    /// <summary>
    /// Tells whether findings on an element are wanted. <see cref="Report"/> drops the others by itself; a rule asks only to save itself
    /// the work of measuring them.
    /// </summary>
    /// <param name="target">The canonical ref of the element.</param>
    /// <returns><see langword="true"/> when <see cref="LintOptions.Scope"/> is empty or covers the element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    public bool IsInScope(ElementRef target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return _scope is null || _scope.Contains(target);
    }

    /// <summary>
    /// Reports a finding of the rule. The linter adds the code, the severity, the thresholds in effect and the message: the template of the
    /// code in the registry, followed by <paramref name="detail"/>.
    /// </summary>
    /// <param name="target">
    /// The canonical ref of the element the finding is about, for example <c>ElementRef.Of(shape)</c>. A finding outside the scope of the
    /// options is dropped.
    /// </param>
    /// <param name="detail">
    /// What is specific to this finding, as a sentence, or <see langword="null"/>. Never put document text into it: pass the text as a value
    /// and write its placeholder, so that it is truncated and escaped.
    /// </param>
    /// <param name="values">
    /// What the rule measured or found, with different names. The values, and after them the thresholds, fill the <c>{name}</c> placeholders
    /// of the template and of <paramref name="detail"/>.
    /// </param>
    /// <param name="suggestedOps">
    /// The operations that clear or reduce the problem when they are applied as one batch in this order, or <see langword="null"/> when the
    /// fix is not mechanical (FR-AIX-052). Where several fixes are possible, suggest the one that changes least.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="values"/> contains <see langword="null"/> or a name twice, or <paramref name="suggestedOps"/> contains
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">The call of <see cref="ILintRule.Check"/> that the context belongs to has returned.</exception>
    public void Report(
        ElementRef target,
        string? detail = null,
        IReadOnlyList<LintValue>? values = null,
        IReadOnlyList<DeckOperation>? suggestedOps = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (_isClosed)
        {
            throw new InvalidOperationException("The check of rule " + _rule.Descriptor.Id + " has ended; a rule reports only while its Check method runs.");
        }

        // The misuse checks come before the scope and the limit, so that a defect of a rule does not depend on the options.
        LintValue[] measured = values is null ? [] : [.. values];
        CheckValues(measured);
        DeckOperation[] operations = suggestedOps is null ? [] : [.. suggestedOps];
        if (Array.IndexOf(operations, null) >= 0)
        {
            throw new ArgumentException("The suggested operations must not contain null.", nameof(suggestedOps));
        }

        if (!IsInScope(target))
        {
            return;
        }

        if (_findings.Count >= _capacity)
        {
            Dropped++;
            return;
        }

        string message = MessageOf(detail, measured);
        _findings.Add(new LintFinding(_rule.Descriptor.Id, _rule.Severity, target, message, measured, _rule.Thresholds, operations));
    }

    /// <summary>Gets what several rules of a run need and is expensive, which is made once in a run. The deck does not change during one.</summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <param name="key">Its name.</param>
    /// <param name="make">Makes it.</param>
    /// <returns>The object.</returns>
    internal T GetShared<T>(string key, Func<T> make)
        where T : class
    {
        if (!_shared.TryGetValue(key, out object? found))
        {
            found = make();
            _shared.Add(key, found);
        }

        return (T)found;
    }

    /// <summary>Ends the call: the rule can no longer report through this context.</summary>
    internal void Close()
    {
        _isClosed = true;
    }

    private static void CheckValues(LintValue[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] is not { } value)
            {
                throw new ArgumentException("The values must not contain null.", nameof(values));
            }

            if (Array.FindIndex(values, item => string.Equals(item.Name, value.Name, StringComparison.Ordinal)) < i)
            {
                throw new ArgumentException("The value '" + value.Name + "' is given twice.", nameof(values));
            }
        }
    }

    private string MessageOf(string? detail, LintValue[] values)
    {
        var arguments = new (string Name, string Value)[values.Length + _rule.Thresholds.Count];
        for (int i = 0; i < arguments.Length; i++)
        {
            LintValue value = i < values.Length ? values[i] : _rule.Thresholds[i - values.Length];
            arguments[i] = (value.Name, value.ToString());
        }

        string message = CodeMessage.Fill(_rule.Descriptor.Info.MessageTemplate, arguments);
        return string.IsNullOrEmpty(detail) ? message : message + " " + CodeMessage.Fill(detail, arguments);
    }
}
