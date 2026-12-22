// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Animation;

/// <summary>The effects of a timing: finding them, removing them, and the times of their groups (spec 20 section 6.2).</summary>
internal static class EffectNodes
{
    /// <summary>Gets the effects of a timing in document order.</summary>
    /// <param name="timing">The timing.</param>
    /// <returns>The effects.</returns>
    public static List<TimeNode> Of(SlideTiming timing)
    {
        return timing.RootOrNull is { } root ? [.. NodesOf(root).Where(BehaviorTargets.IsEffect)] : [];
    }

    /// <summary>Gets a node and what is below it, in document order.</summary>
    /// <param name="start">The node.</param>
    /// <returns>The nodes.</returns>
    public static List<TimeNode> NodesOf(TimeNode start)
    {
        List<TimeNode> nodes = [];
        SlideTiming.CollectSubtree(start, nodes);
        return nodes;
    }

    /// <summary>Gets the shape that an effect animates.</summary>
    /// <param name="effect">The effect.</param>
    /// <returns>The ID of the shape, or <see langword="null"/>.</returns>
    public static uint? ShapeOf(TimeNode effect)
    {
        return ShapeOf(BehaviorTargets.Resolve(effect));
    }

    /// <summary>Gets the shape that a target names.</summary>
    /// <param name="target">The target.</param>
    /// <returns>The ID of the shape, or <see langword="null"/>.</returns>
    public static uint? ShapeOf(AnimationTarget? target)
    {
        return target switch
        {
            ShapeTarget shape => shape.ShapeId,
            InkTarget ink => ink.ShapeId,
            _ => null,
        };
    }

    /// <summary>Removes a node from the list that holds it.</summary>
    /// <param name="node">The node.</param>
    public static void Detach(TimeNode node)
    {
        if (node.Parent is TimeNode parent && parent.ChildrenOrNull?.Remove(node) != true)
        {
            _ = parent.SubNodesOrNull?.Remove(node);
        }
    }

    /// <summary>
    /// Removes an effect with the groups and the sequence that it leaves empty, and the build entry that no effect needs any more. The groups after it in the click group move up by the time that
    /// its group got shorter.
    /// </summary>
    /// <param name="timing">The timing.</param>
    /// <param name="effect">The effect.</param>
    public static void Remove(SlideTiming timing, TimeNode effect)
    {
        uint? shape = ShapeOf(effect);
        uint? build = effect.Timing.GroupId;
        var group = effect.Parent as TimeNode;
        long end = group is null ? 0 : EndOf(group);
        Detach(effect);
        if (group is not null && group.Parent is TimeNode clickGroup && clickGroup.Parent is SequenceTimeNode sequence)
        {
            Close(group, clickGroup, sequence, end);
        }

        if (shape is { } id && build is { } groupId)
        {
            _ = BuildListMaintenance.RemoveUnused(timing, id, groupId);
        }
    }

    /// <summary>Gets when the last effect of a group ends, counted from the start of the group (FR-ANI-262).</summary>
    /// <param name="group">The group.</param>
    /// <returns>The time in milliseconds; what has no end counts as 0.</returns>
    public static long EndOf(TimeNode group)
    {
        long end = 0;
        foreach (TimeNode effect in group.ChildrenOrNull ?? Enumerable.Empty<TimeNode>())
        {
            end = Math.Max(end, DelayOf(effect) + (ActiveDurationOf(effect) ?? 0));
        }

        return Math.Min(end, TimeValue.MaxMilliseconds);
    }

    /// <summary>Gets the delay of the first start condition of a node.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The delay in milliseconds, 0 for one without a number.</returns>
    public static long DelayOf(TimeNode node)
    {
        return node.Timing.StartConditionsOrNull is { Count: > 0 } conditions ? conditions[0].EffectiveDelay.Milliseconds ?? 0 : 0;
    }

    /// <summary>Sets the delay of the first start condition of a node.</summary>
    /// <param name="node">The node.</param>
    /// <param name="milliseconds">The delay; what a time cannot hold is cut off.</param>
    public static void SetDelay(TimeNode node, long milliseconds)
    {
        var delay = TimeValue.FromMilliseconds((uint)Math.Clamp(milliseconds, 0, TimeValue.MaxMilliseconds));
        ConditionList conditions = node.Timing.StartConditions;
        if (conditions.Count == 0)
        {
            conditions.Add(new TimeCondition(delay: delay));
        }
        else if (conditions[0].Delay != delay)
        {
            conditions.Replace(0, conditions[0] with { Delay = delay });
        }
    }

    // The time that a node takes with its repeats, or null when it has no end. The depth is that of the tree, which has a limit.
    private static long? ActiveDurationOf(TimeNode node)
    {
        CommonTimeNode timing = node.Timing;
        long? once = 0;
        if (timing.Duration is { } duration)
        {
            once = duration.Milliseconds;
        }
        else
        {
            foreach (TimeNode child in node.ChildrenOrNull ?? Enumerable.Empty<TimeNode>())
            {
                once = Math.Max(once.Value, DelayOf(child) + (ActiveDurationOf(child) ?? 0));
            }
        }

        if (once is not { } length || timing.RepeatCount?.IsIndefinite == true || timing.RepeatDuration?.IsIndefinite == true)
        {
            return null;
        }

        double total = length;
        if (timing.Speed is { Units: > 0 } speed)
        {
            total = total * 100_000 / speed.Units;
        }

        total *= timing.AutoReverse == true ? 2 : 1;
        if (timing.RepeatCount?.Count is { } count)
        {
            total *= count;
        }

        if (timing.RepeatDuration?.Milliseconds is { } limit)
        {
            total = timing.RepeatCount is null ? limit : Math.Min(total, limit);
        }

        return (long)Math.Min(Math.Round(total, MidpointRounding.AwayFromZero), TimeValue.MaxMilliseconds);
    }

    private static void Close(TimeNode group, TimeNode clickGroup, SequenceTimeNode sequence, long end)
    {
        TimeNodeList groups = clickGroup.Children;
        int index = groups.IndexOf(group);
        if (index >= 0)
        {
            bool isEmpty = group.ChildrenOrNull is not { Count: > 0 };
            long earlier = isEmpty
                ? index + 1 < groups.Count ? DelayOf(groups[index + 1]) - DelayOf(group) : 0
                : end - EndOf(group);
            for (int i = index + 1; earlier != 0 && i < groups.Count; i++)
            {
                SetDelay(groups[i], DelayOf(groups[i]) - earlier);
            }

            if (isEmpty)
            {
                _ = groups.Remove(group);
            }
        }

        if (groups.Count > 0)
        {
            return;
        }

        Detach(clickGroup);
        if (sequence.ChildrenOrNull is not { Count: > 0 })
        {
            Detach(sequence);
        }
        else if (sequence.Timing.NodeType == TimeNodeType.InteractiveSequence)
        {
            // The click that starts the sequence starts its first click group as well.
            SetDelay(sequence.Children[0], 0);
        }
    }
}
