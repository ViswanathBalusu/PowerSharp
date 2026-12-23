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

    /// <summary>Gets the effects of a shape with a group ID, in document order.</summary>
    /// <param name="timing">The timing.</param>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <param name="groupId">The ID of the group.</param>
    /// <returns>The effects.</returns>
    public static List<ParallelTimeNode> OfGroup(SlideTiming timing, uint shapeId, uint groupId)
    {
        return [.. Of(timing).OfType<ParallelTimeNode>().Where(effect => effect.Timing.GroupId == groupId && ShapeOf(effect) == shapeId)];
    }

    /// <summary>Gets the target that a node has itself.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The target, or <see langword="null"/>.</returns>
    public static AnimationTarget? TargetOf(TimeNode node)
    {
        return node switch
        {
            BehaviorNode behavior => behavior.Target,
            MediaTimeNode media => media.Target,
            _ => null,
        };
    }

    /// <summary>Lets everything in an effect that animates a shape animate something else.</summary>
    /// <param name="effect">The effect.</param>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <param name="target">The new target.</param>
    public static void SetTarget(TimeNode effect, uint shapeId, AnimationTarget target)
    {
        foreach (TimeNode node in NodesOf(effect))
        {
            if (ShapeOf(TargetOf(node)) != shapeId || TargetOf(node) == target)
            {
                continue;
            }

            SetTargetOf(node, target);
        }
    }

    /// <summary>Sets the target that a node has itself.</summary>
    /// <param name="node">The node, which has one.</param>
    /// <param name="target">The new target.</param>
    public static void SetTargetOf(TimeNode node, AnimationTarget target)
    {
        if (node is BehaviorNode behavior)
        {
            behavior.Target = target;
        }
        else
        {
            ((MediaTimeNode)node).Target = target;
        }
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
    /// Removes an effect with the groups and the sequence that it leaves empty, and the build entry that no effect needs any more. The others keep their triggers, as in PowerPoint: what started
    /// with or after a click effect that goes joins the effects before it, and the groups after it move up.
    /// </summary>
    /// <param name="timing">The timing.</param>
    /// <param name="effect">The effect.</param>
    public static void Remove(SlideTiming timing, TimeNode effect)
    {
        if (effect.Parent is TimeNode { Parent: TimeNode { Parent: SequenceTimeNode sequence } } && timing.IsCanonical)
        {
            Remove(timing, sequence, [effect]);
            return;
        }

        uint? shape = ShapeOf(effect);
        ModelNode? parent = effect.Parent;
        Detach(effect);
        while (parent is ParallelTimeNode { ChildrenOrNull.Count: 0, Timing.NodeType: not TimeNodeType.TimingRoot, Parent: TimeNode next } empty)
        {
            Detach(empty);
            parent = next;
        }

        RemoveBuild(timing, shape, effect.Timing.GroupId);
    }

    /// <summary>Removes effects of a sequence, as <see cref="Remove(SlideTiming, TimeNode)"/> does with one.</summary>
    /// <param name="timing">The timing; its structure is canonical.</param>
    /// <param name="sequence">The sequence.</param>
    /// <param name="effects">The effects.</param>
    public static void Remove(SlideTiming timing, SequenceTimeNode sequence, IReadOnlyCollection<TimeNode> effects)
    {
        HashSet<(uint? Shape, uint? Group)> builds = [.. effects.Select(static effect => (ShapeOf(effect), effect.Timing.GroupId))];
        var removed = new HashSet<TimeNode>(effects, ReferenceEqualityComparer.Instance);
        var groups = new GroupBuilder(sequence);
        _ = groups.Entries.RemoveAll(entry => removed.Contains(entry.Effect));
        groups.Apply();
        builds.ExceptWith(Of(timing).Select(static effect => (ShapeOf(effect), effect.Timing.GroupId)));
        foreach ((uint? shape, uint? group) in builds)
        {
            RemoveBuild(timing, shape, group);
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
            end = Math.Max(end, EffectDurations.EndForGroups(effect));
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

    /// <summary>Gets the time that a node takes with its repeats.</summary>
    /// <param name="node">The node. The depth is that of the tree, which has a limit.</param>
    /// <returns>The time in milliseconds, or <see langword="null"/> when it has no end.</returns>
    public static long? ActiveDurationOf(TimeNode node)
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

    private static void RemoveBuild(SlideTiming timing, uint? shape, uint? group)
    {
        if (shape is { } id && group is { } groupId)
        {
            _ = BuildListMaintenance.RemoveUnused(timing, id, groupId);
        }
    }
}
