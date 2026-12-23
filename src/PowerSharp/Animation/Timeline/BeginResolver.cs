// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Animation;

/// <summary>Compiles the conditions of nodes and finds when they let a node start (FR-ANI-401, FR-ANI-402).</summary>
internal static class BeginResolver
{
    /// <summary>Compiles conditions.</summary>
    /// <param name="conditions">The conditions, or <see langword="null"/>.</param>
    /// <param name="self">The index of the node that has them.</param>
    /// <param name="parent">The index of its container, which an event without a target means.</param>
    /// <param name="indexOf">The index of each node by its ID.</param>
    /// <param name="problem">What the engine cannot follow, or <see langword="null"/>.</param>
    /// <returns>The compiled conditions.</returns>
    public static TimeGraphCondition[] Compile(ConditionList? conditions, int self, int parent, IReadOnlyDictionary<uint, int> indexOf, ref string? problem)
    {
        if (conditions is not { Count: > 0 })
        {
            return [];
        }

        var compiled = new TimeGraphCondition[conditions.Count];
        for (int i = 0; i < compiled.Length; i++)
        {
            compiled[i] = Compile(conditions[i], self, parent, indexOf, ref problem);
        }

        return compiled;
    }

    /// <summary>Gets the first time that delays give, without the conditions that wait for something else.</summary>
    /// <param name="conditions">The conditions; none means the base itself.</param>
    /// <param name="baseTime">The start of the container, or the end of the node before in a sequence.</param>
    /// <returns>The time, or infinity.</returns>
    public static double Earliest(ReadOnlySpan<TimeGraphCondition> conditions, double baseTime)
    {
        if (conditions.IsEmpty)
        {
            return baseTime;
        }

        double earliest = double.PositiveInfinity;
        foreach (TimeGraphCondition condition in conditions)
        {
            if (condition.Event == TimeGraphEvent.Offset)
            {
                earliest = Math.Min(earliest, baseTime + condition.Delay);
            }
        }

        return earliest;
    }

    private static TimeGraphCondition Compile(TimeCondition condition, int self, int parent, IReadOnlyDictionary<uint, int> indexOf, ref string? problem)
    {
        if (condition.EffectiveDelay.Milliseconds is not { } delay)
        {
            return new TimeGraphCondition(TimeGraphEvent.Indefinite, double.PositiveInfinity);
        }

        var element = condition.Target as ElementReference;
        switch (condition.Event)
        {
            case null when condition.Target is null or RuntimeNodeReference:
                return new TimeGraphCondition(TimeGraphEvent.Offset, delay);
            case null or TriggerEvent.Begin or TriggerEvent.OnBegin or TriggerEvent.End or TriggerEvent.OnEnd:
                TimeGraphEvent kind = condition.Event is TriggerEvent.End or TriggerEvent.OnEnd ? TimeGraphEvent.End : TimeGraphEvent.Begin;
                if (condition.Target is TimeNodeReference reference)
                {
                    if (indexOf.TryGetValue(reference.TimeNodeId, out int index))
                    {
                        return new TimeGraphCondition(kind, delay, index);
                    }

                    problem ??= "A condition names the time node " + reference.TimeNodeId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", which is not there.";
                    return new TimeGraphCondition(TimeGraphEvent.Never, delay);
                }

                return element is null ? new TimeGraphCondition(kind, delay, parent < 0 ? self : parent) : new TimeGraphCondition(TimeGraphEvent.Never, delay);
            case TriggerEvent.OnNext:
                return new TimeGraphCondition(TimeGraphEvent.Next, delay);
            case TriggerEvent.OnClick when element is { ShapeId: { } shape }:
                return new TimeGraphCondition(TimeGraphEvent.Shape, delay, ShapeId: shape);
            case TriggerEvent.OnClick when element is { Kind: ElementTargetKind.Slide } or null:
                return new TimeGraphCondition(TimeGraphEvent.Next, delay);
            case TriggerEvent.OnMediaBookmark when element is { ShapeId: { } shape }:
                return new TimeGraphCondition(TimeGraphEvent.Bookmark, delay, ShapeId: shape, Bookmark: element.BookmarkName);
            case TriggerEvent.OnStopAudio:
                return new TimeGraphCondition(TimeGraphEvent.StopSounds, delay);
            default:
                // Double clicks, the mouse over a shape and going back are not part of an input.
                return new TimeGraphCondition(TimeGraphEvent.Never, delay);
        }
    }
}
