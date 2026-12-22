// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Formats.Pptx.SmartArt;

namespace PowerSharp.SmartArt;

/// <summary>
/// The points that the iteration of a <c>dgm:forEach</c>, <c>dgm:if</c> or <c>dgm:presOf</c> selects (FR-SMA-134, FR-SMA-135, spec 18 section 6.3).
/// </summary>
/// <remarks>
/// Definitions can be hostile: a step must not give more than <see cref="MaxResults"/> points, and all selections of one selector together
/// must not walk more than <see cref="MaxWork"/> points, so that long attribute lists and many iterations end.
/// </remarks>
internal sealed class IterationSelector
{
    /// <summary>The most points one iteration step may give (<c>SmartArtMaxIterationResults</c>, spec 18 section 8.3).</summary>
    internal const int MaxResults = 10_000;

    /// <summary>The most points all selections of one build walk over.</summary>
    internal const long MaxWork = 10_000_000;

    private readonly DataNavigator _navigator;
    private readonly CancellationToken _cancellationToken;
    private long _work;

    internal IterationSelector(DataNavigator navigator, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(navigator);
        _navigator = navigator;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Gets the limit that a selection broke, or <see langword="null"/>. Every later selection fails as well.</summary>
    internal DiagramLimit? Limit { get; private set; }

    /// <summary>Selects the points of an iteration.</summary>
    /// <param name="context">The context point.</param>
    /// <param name="iteration">The iteration.</param>
    /// <returns>The points in document order without repetitions (in reverse when the last step walks backwards), or <see langword="null"/> when a limit was broken (<see cref="Limit"/>).</returns>
    internal IReadOnlyList<SmartArtPoint>? Select(SmartArtPoint context, Iteration iteration)
    {
        ArgumentNullException.ThrowIfNull(context);
        int steps = Math.Max(1, Math.Max(
            Math.Max(iteration.Axis.Count, iteration.PointType.Count),
            Math.Max(Math.Max(iteration.HideLastTransition.Count, iteration.Start.Count), Math.Max(iteration.Count.Count, iteration.Step.Count))));
        List<SmartArtPoint> current = [context];
        for (int i = 0; i < steps && current.Count > 0 && Limit is null; i++)
        {
            current = Step(
                current,
                At(iteration.Axis, i, AxisType.None),
                At(iteration.PointType, i, ElementTypeFilter.All),
                At(iteration.HideLastTransition, i, true),
                At(iteration.Start, i, 1),
                At(iteration.Count, i, 0),
                At(iteration.Step, i, 1));
        }

        if (Limit is not null)
        {
            return null;
        }

        // PowerPoint instantiates a walk backwards in the order of the walk.
        if (At(iteration.Step, steps - 1, 1) < 0)
        {
            current.Reverse();
        }

        return current;

        // A shorter list repeats its last entry, and an empty one has the default.
        static T At<T>(IReadOnlyList<T> values, int index, T absent)
        {
            return values.Count == 0 ? absent : values[Math.Min(index, values.Count - 1)];
        }
    }

    private List<SmartArtPoint> Step(
        List<SmartArtPoint> current, AxisType axis, ElementTypeFilter filter, bool hideLastTransition, int start, int count, int step)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        var found = new HashSet<SmartArtPoint>(ReferenceEqualityComparer.Instance);

        // The axes self and none walk no sibling sequence, so nothing is hidden from them.
        bool hides = hideLastTransition && axis is not (AxisType.Self or AxisType.None);
        foreach (SmartArtPoint point in current)
        {
            // The search for the preceding points first collects the ancestors.
            _work += axis == AxisType.Preceding ? 1 + _navigator.DepthOf(point) : 1;
            Pick(
                _navigator.Walk(point, axis).Where(candidate => ++_work <= MaxWork && Passes(candidate, filter) && !(hides && _navigator.IsLastSiblingTransition(candidate))),
                start,
                count,
                step,
                found);
            if (_work > MaxWork || found.Count > MaxResults)
            {
                Limit = new DiagramLimit("SmartArtMaxIterationResults", _work > MaxWork ? MaxWork : MaxResults);
                return [];
            }
        }

        return InDocumentOrder(found);
    }

    // Each point is looked up once, and a set that was filled in document order, the usual case, is not sorted again.
    private List<SmartArtPoint> InDocumentOrder(HashSet<SmartArtPoint> found)
    {
        var points = new SmartArtPoint[found.Count];
        int[] orders = new int[found.Count];
        found.CopyTo(points);
        bool sorted = true;
        for (int i = 0; i < points.Length; i++)
        {
            orders[i] = _navigator.OrderOf(points[i]);
            sorted &= i == 0 || orders[i - 1] < orders[i];
        }

        if (!sorted)
        {
            Array.Sort(orders, points);
        }

        return [.. points];
    }

    // st counts from 1, or from the end when it is negative; 0 counts as 1 for st and for step. A walk forward from the start needs no list, so
    // that the first of thousands of following siblings costs one step.
    private static void Pick(IEnumerable<SmartArtPoint> candidates, int start, int count, int step, HashSet<SmartArtPoint> found)
    {
        int stride = step == 0 ? 1 : step;
        int picked = 0;
        if (start >= 0 && stride > 0)
        {
            long next = Math.Max(start, 1) - 1;
            long index = 0;
            foreach (SmartArtPoint candidate in candidates)
            {
                if (index++ == next)
                {
                    _ = found.Add(candidate);
                    next += stride;
                    if (++picked == count || found.Count > MaxResults)
                    {
                        break;
                    }
                }
            }

            return;
        }

        var list = new List<SmartArtPoint>(candidates);
        long at = start < 0 ? (long)list.Count + start : Math.Max(start, 1) - 1;
        for (; at >= 0 && at < list.Count && (count <= 0 || picked < count); picked++, at += stride)
        {
            _ = found.Add(list[(int)at]);
        }
    }

    private static bool Passes(SmartArtPoint point, ElementTypeFilter filter)
    {
        PointType type = point.Type;
        return filter switch
        {
            ElementTypeFilter.All => true,
            ElementTypeFilter.Document => type == PointType.Document,
            ElementTypeFilter.Node => type is PointType.Node or PointType.Assistant,
            ElementTypeFilter.Normal => type == PointType.Node,
            ElementTypeFilter.NonNormal => type != PointType.Node,
            ElementTypeFilter.Assistant => type == PointType.Assistant,
            ElementTypeFilter.NonAssistant => type != PointType.Assistant,
            ElementTypeFilter.ParentTransition => type == PointType.ParentTransition,
            ElementTypeFilter.SiblingTransition => type == PointType.SiblingTransition,
            ElementTypeFilter.Presentation => type == PointType.Presentation,
            _ => false,
        };
    }
}
