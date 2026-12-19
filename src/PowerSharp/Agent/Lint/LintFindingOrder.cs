// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// The order of the findings of a report (FR-AIX-162): the position of the page in the deck, the ref, the rule code. It depends on the
/// deck and the findings only, not on how rules are registered.
/// </summary>
internal sealed class LintFindingOrder
{
    private readonly Dictionary<uint, int> _slideIndexes;

    /// <summary>Creates the order of a deck.</summary>
    /// <param name="slides">The slides, in deck order.</param>
    internal LintFindingOrder(ReadOnlySpan<Slide> slides)
    {
        _slideIndexes = new Dictionary<uint, int>(slides.Length);
        for (int i = 0; i < slides.Length; i++)
        {
            _ = _slideIndexes.TryAdd(slides[i].Id, i);
        }
    }

    /// <summary>Returns findings in order. Findings of one rule on one ref keep the order in which the rule reported them.</summary>
    /// <param name="findings">The findings, those of one rule in report order.</param>
    /// <returns>The sorted findings.</returns>
    internal LintFinding[] Sort(IReadOnlyList<LintFinding> findings)
    {
        var keyed = new (LintFinding Finding, int Sequence)[findings.Count];
        for (int i = 0; i < keyed.Length; i++)
        {
            keyed[i] = (findings[i], i);
        }

        Array.Sort(keyed, Compare);
        return Array.ConvertAll(keyed, static item => item.Finding);
    }

    /// <summary>Compares two refs: by page, then step by step with an element before what is inside it, then by text range.</summary>
    /// <param name="left">The first ref.</param>
    /// <param name="right">The second ref.</param>
    /// <returns>A negative number, 0 or a positive number.</returns>
    internal int Compare(ElementRef left, ElementRef right)
    {
        int order = PageOf(left.Scope).CompareTo(PageOf(right.Scope));
        if (order == 0)
        {
            order = string.CompareOrdinal(left.Scope.Name, right.Scope.Name);
        }

        ReadOnlySpan<RefStep> leftSteps = left.StepSpan;
        ReadOnlySpan<RefStep> rightSteps = right.StepSpan;
        for (int i = 0; order == 0 && i < Math.Min(leftSteps.Length, rightSteps.Length); i++)
        {
            order = KeyOf(leftSteps[i]).CompareTo(KeyOf(rightSteps[i]));
            if (order == 0)
            {
                order = string.CompareOrdinal(leftSteps[i].Key, rightSteps[i].Key);
            }
        }

        if (order == 0)
        {
            order = leftSteps.Length.CompareTo(rightSteps.Length);
        }

        return order != 0 ? order : RangeOf(left).CompareTo(RangeOf(right));
    }

    private static (int Kind, uint Id, int Index, int Column) KeyOf(RefStep step)
    {
        return ((int)step.Kind, step.Id, step.Index, step.Column);
    }

    // The whole element sorts before every range of its text.
    private static (int Start, int End) RangeOf(ElementRef reference)
    {
        return reference.Range is { } range ? (range.Start, range.End) : (-1, -1);
    }

    private int Compare((LintFinding Finding, int Sequence) left, (LintFinding Finding, int Sequence) right)
    {
        int order = Compare(left.Finding.Ref, right.Finding.Ref);
        if (order == 0)
        {
            order = string.CompareOrdinal(left.Finding.RuleId, right.Finding.RuleId);
        }

        return order != 0 ? order : left.Sequence.CompareTo(right.Sequence);
    }

    // The place of a page in the report: its group, the index of its slide, its ID, and whether it is the slide or the notes of the slide.
    private (int Group, int SlideIndex, uint Id, int Part) PageOf(RefScope scope)
    {
        return scope.Kind switch
        {
            RefScopeKind.Deck => (0, 0, 0, 0),
            RefScopeKind.Section => (1, 0, scope.Id, 0),
            RefScopeKind.Slide => (2, _slideIndexes.GetValueOrDefault(scope.Id, int.MaxValue), scope.Id, 0),
            RefScopeKind.Notes => (2, _slideIndexes.GetValueOrDefault(scope.Id, int.MaxValue), scope.Id, 1),
            RefScopeKind.Master => (3, 0, scope.Id, 0),
            RefScopeKind.Layout => (4, 0, scope.Id, 0),
            _ => (5 + (int)scope.Kind, 0, scope.Id, 0),
        };
    }
}
