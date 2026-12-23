// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>How long nodes run (FR-ANI-405). Times are milliseconds, and infinity stands for a node without an end.</summary>
internal static class DurationResolver
{
    /// <summary>Gets the time of all passes of a node, in its own time, that is before its speed.</summary>
    /// <param name="node">The node.</param>
    /// <param name="simple">The duration of one pass in one direction.</param>
    /// <returns>The time.</returns>
    public static double Local(TimeGraphNode node, double simple)
    {
        if (simple <= 0)
        {
            return 0;
        }

        double pass = node.AutoReverse ? simple * 2 : simple;

        // A count of 0 has no meaning in SMIL; the effect runs once.
        double count = node.HasRepeatCount && node.RepeatCount > 0 ? node.RepeatCount : 1;
        double total = pass * count;
        return double.IsNaN(node.RepeatDuration) ? total : node.HasRepeatCount ? Math.Min(total, node.RepeatDuration) : node.RepeatDuration;
    }

    /// <summary>Gets the time of all passes of a node in the time of its container.</summary>
    /// <param name="node">The node.</param>
    /// <param name="simple">The duration of one pass in one direction.</param>
    /// <returns>The time.</returns>
    public static double Active(TimeGraphNode node, double simple)
    {
        return Local(node, simple) / Math.Abs(node.Speed);
    }

    /// <summary>Gets the duration of one pass of a node whose passes have a time of their own, or of a node without children.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The duration.</returns>
    public static double Simple(TimeGraphNode node)
    {
        double one = SinglePart(node);
        return node.Iteration is { } iteration ? one + iteration.Extent(one) : one;
    }

    /// <summary>Gets the duration of one pass over one part of an iterated text.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The duration.</returns>
    public static double SinglePart(TimeGraphNode node)
    {
        return !double.IsNaN(node.Duration) ? node.Duration : node.OwnSchedule?.Duration ?? 0;
    }
}
