// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.SmartArt;

/// <summary>
/// The points that the iteration of a <c>dgm:forEach</c>, <c>dgm:if</c> or <c>dgm:presOf</c> selects (FR-SMA-134, FR-SMA-135, spec 18 section 6.3).
/// </summary>
/// <remarks>
/// <para>
/// The rules are those that PowerPoint shows (docs/smartart/engine-notes.md): the axis list gives the number of steps, a list that is too short has the
/// schema default, and the picks of a step stand in the order of the points they come from, with repetitions.
/// </para>
/// <para>
/// Definitions can be hostile: a step must not give more points than <see cref="ResourceLimits.SmartArtMaxIterationResults"/>, and all selections of one
/// selector together must not walk more than a thousand times as many, so that long attribute lists and many iterations end.
/// </para>
/// </remarks>
internal sealed class IterationSelector
{
    private const long WorkPerResult = 1_000;

    private readonly DataNavigator _navigator;
    private readonly CancellationToken _cancellationToken;
    private readonly int _maxResults;
    private readonly long _maxWork;
    private long _work;

    internal IterationSelector(DataNavigator navigator, ResourceLimits limits, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(navigator);
        ArgumentNullException.ThrowIfNull(limits);
        _navigator = navigator;
        _cancellationToken = cancellationToken;
        _maxResults = limits.SmartArtMaxIterationResults;
        _maxWork = _maxResults * WorkPerResult;
    }

    /// <summary>Gets or sets who hears of the nodes that a step down the tree leaves out, for an explanation.</summary>
    internal Action<SmartArtPoint, HiddenReason>? Excluded { get; set; }

    /// <summary>Gets the limit that a selection broke, or <see langword="null"/>. Every later selection fails as well.</summary>
    internal DiagramLimit? Limit { get; private set; }

    /// <summary>Selects the points of an iteration.</summary>
    /// <param name="context">The context point.</param>
    /// <param name="iteration">The iteration.</param>
    /// <returns>The points; one that several points of the step before lead to is there several times. <see langword="null"/> when a limit was broken (<see cref="Limit"/>).</returns>
    internal IReadOnlyList<SmartArtPoint>? Select(SmartArtPoint context, Iteration iteration)
    {
        ArgumentNullException.ThrowIfNull(context);
        List<SmartArtPoint> current = [context];
        for (int i = 0; i < iteration.Axis.Count && current.Count > 0 && Limit is null; i++)
        {
            current = Step(current, iteration, i);
        }

        return Limit is null ? current : null;
    }

    /// <summary>Finds the place of a point among its siblings that pass the last step of an iteration (<c>pos</c> and <c>revPos</c>).</summary>
    /// <param name="point">The point.</param>
    /// <param name="iteration">The iteration that selected it.</param>
    /// <returns>The place, from 1, and the number of these siblings; (0, 0) when the point is not one of them, as the document point.</returns>
    internal (int Position, int Count) FindPosition(SmartArtPoint point, Iteration iteration)
    {
        if (_navigator.ParentOf(point) is not { } parent)
        {
            return (0, 0);
        }

        int last = iteration.Axis.Count - 1;
        ElementTypeFilter filter = At(iteration.PointType, last, ElementTypeFilter.All);
        bool hides = At(iteration.HideLastTransition, last, true);
        IReadOnlyList<SmartArtPoint> siblings = _navigator.ChildSequence(parent);
        int position = 0;
        int count = 0;
        _work += siblings.Count;
        if (_work > _maxWork)
        {
            Limit = new DiagramLimit(nameof(ResourceLimits.SmartArtMaxIterationResults), _maxWork);
            return (0, 0);
        }

        foreach (SmartArtPoint sibling in siblings)
        {
            if (Passes(sibling, filter) && !(hides && _navigator.IsLastSiblingTransition(sibling)))
            {
                count++;
                if (ReferenceEquals(sibling, point))
                {
                    position = count;
                }
            }
        }

        return position == 0 ? (0, 0) : (position, count);
    }

    private static T At<T>(IReadOnlyList<T> values, int index, T absent)
    {
        return index < values.Count ? values[index] : absent;
    }

    private List<SmartArtPoint> Step(List<SmartArtPoint> current, Iteration iteration, int index)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        AxisType axis = iteration.Axis[index];
        ElementTypeFilter filter = At(iteration.PointType, index, ElementTypeFilter.All);
        int start = At(iteration.Start, index, 1);
        int count = At(iteration.Count, index, 0);
        int step = At(iteration.Step, index, 1);

        // The axis self walks no sibling sequence, so nothing is hidden from it.
        bool hides = At(iteration.HideLastTransition, index, true) && axis != AxisType.Self;
        var found = new List<SmartArtPoint>();
        foreach (SmartArtPoint point in current)
        {
            _work++;
            int picked = found.Count;
            Pick(
                _navigator.Walk(point, axis).Where(candidate => ++_work <= _maxWork && Passes(candidate, filter) && !(hides && _navigator.IsLastSiblingTransition(candidate))),
                start,
                count,
                step == 0 ? 1 : step,
                found);
            if (Excluded is { } excluded && axis is AxisType.Child or AxisType.Descendant or AxisType.DescendantOrSelf)
            {
                Explain(excluded, point, axis, filter, found, picked);
            }

            if (_work > _maxWork || found.Count > _maxResults)
            {
                Limit = new DiagramLimit(nameof(ResourceLimits.SmartArtMaxIterationResults), _work > _maxWork ? _maxWork : _maxResults);
                return [];
            }
        }

        return found;
    }

    // Only filters of kinds of nodes can hide a node; the others choose transitions and the like.
    private void Explain(Action<SmartArtPoint, HiddenReason> excluded, SmartArtPoint point, AxisType axis, ElementTypeFilter filter, List<SmartArtPoint> found, int picked)
    {
        var chosen = new HashSet<SmartArtPoint>(found.Skip(picked), ReferenceEqualityComparer.Instance);
        bool ofNodes = filter is ElementTypeFilter.Node or ElementTypeFilter.Normal or ElementTypeFilter.NonNormal or ElementTypeFilter.Assistant or ElementTypeFilter.NonAssistant;
        foreach (SmartArtPoint candidate in _navigator.Walk(point, axis))
        {
            if (++_work > _maxWork)
            {
                return;
            }

            if (candidate.Type is PointType.Node or PointType.Assistant && !chosen.Contains(candidate))
            {
                if (Passes(candidate, filter))
                {
                    excluded(candidate, HiddenReason.CountLimited);
                }
                else if (ofNodes)
                {
                    excluded(candidate, HiddenReason.TypeFiltered);
                }
            }
        }
    }

    // st counts from 1, or from the end when it is negative; 0 counts as 1. cnt is no number of picks but bounds the places, st to st + cnt - 1, that the
    // walk may visit, so that it never stops a walk backwards. A walk forward from the start needs no list, so that the first of thousands of following
    // siblings costs one step.
    private void Pick(IEnumerable<SmartArtPoint> candidates, int start, int count, int step, List<SmartArtPoint> found)
    {
        if (start >= 0 && step > 0)
        {
            long next = Math.Max(start, 1) - 1;
            long end = count > 0 ? next + count : long.MaxValue;
            long index = 0;
            foreach (SmartArtPoint candidate in candidates)
            {
                if (index++ == next)
                {
                    found.Add(candidate);
                    next += step;
                    if (found.Count > _maxResults)
                    {
                        break;
                    }
                }

                if (next >= end)
                {
                    break;
                }
            }

            return;
        }

        var list = new List<SmartArtPoint>(candidates);
        long at = start < 0 ? (long)list.Count + start : Math.Max(start, 1) - 1;
        long bound = count > 0 ? Math.Min(list.Count, at + count) : list.Count;
        for (; at >= 0 && at < bound; at += step)
        {
            found.Add(list[(int)at]);
        }
    }

    internal static bool Passes(SmartArtPoint point, ElementTypeFilter filter)
    {
        PointType type = point.Type;
        return filter switch
        {
            ElementTypeFilter.All => true,
            ElementTypeFilter.Document => type == PointType.Document,
            ElementTypeFilter.Node => type is PointType.Node or PointType.Assistant,
            ElementTypeFilter.Normal => type == PointType.Node,

            // As PowerPoint reads the two: a node that is no normal one, and a node that is no assistant.
            ElementTypeFilter.NonNormal => type == PointType.Assistant,
            ElementTypeFilter.Assistant => type == PointType.Assistant,
            ElementTypeFilter.NonAssistant => type == PointType.Node,
            ElementTypeFilter.ParentTransition => type == PointType.ParentTransition,
            ElementTypeFilter.SiblingTransition => type == PointType.SiblingTransition,
            ElementTypeFilter.Presentation => type == PointType.Presentation,
            _ => false,
        };
    }
}
