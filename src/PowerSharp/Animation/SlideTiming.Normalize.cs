// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Animation;

// Bringing a timing into the structure of PowerPoint (T20.11.07, FR-ANI-154).
public sealed partial class SlideTiming
{
    /// <summary>
    /// Brings the sequences into the structure of PowerPoint, so that their effects can be changed. It uses only rewrites that leave every start and end where it is: it takes out containers that
    /// do nothing but delay what they hold, gives effects without a group or a click group one, splits groups that hold others, and moves settings that all behaviors of an effect share to
    /// the effect. When the timing has something else, it stays as it is.
    /// </summary>
    /// <returns>Whether the structure is canonical now.</returns>
    public bool Normalize()
    {
        if (IsReadOnly || _root is null)
        {
            return !IsReadOnly;
        }

        List<TimeNode> nodes = [];
        CollectSubtree(_root, nodes);
        var plans = new List<(SequenceTimeNode Sequence, List<ClickPlan> Clicks)>();
        foreach (TimeNode node in nodes)
        {
            if (node.Timing.NodeType is not (TimeNodeType.MainSequence or TimeNodeType.InteractiveSequence))
            {
                continue;
            }

            if (node is not SequenceTimeNode sequence)
            {
                return false;
            }

            if (CheckSequence(sequence) is not null)
            {
                if (PlanSequence(sequence) is not { } clicks)
                {
                    return false;
                }

                plans.Add((sequence, clicks));
            }
        }

        using var batch = ChangeBatch.Begin(this);
        foreach ((SequenceTimeNode sequence, List<ClickPlan> clicks) in plans)
        {
            Rebuild(sequence, clicks);
        }

        foreach (TimeNode effect in EffectNodes.Of(this))
        {
            LiftTiming(effect);
        }

        return true;
    }

    // Reads the click groups of a sequence, or returns null when a rewrite could change what is seen.
    private static List<ClickPlan>? PlanSequence(SequenceTimeNode sequence)
    {
        var clicks = new List<ClickPlan>();
        bool isInteractive = sequence.Timing.NodeType == TimeNodeType.InteractiveSequence;
        foreach (TimeNode node in sequence.ChildrenOrNull ?? Enumerable.Empty<TimeNode>())
        {
            // The first group of an interactive sequence starts with it; what starts by itself anywhere else does not wait for a click, so that it is no click group.
            ConditionList? conditions = node.Timing.StartConditionsOrNull;
            bool isFirst = clicks.Count == 0;
            bool isWithSlide = isFirst && !isInteractive && conditions is { Count: 2 } && conditions[1] is { Event: TriggerEvent.OnBegin, Target: TimeNodeReference reference } && reference.TimeNodeId == sequence.Timing.Id && conditions[1].EffectiveDelay == TimeValue.Zero;
            TimeValue expected = isFirst && isInteractive ? TimeValue.Zero : TimeValue.Indefinite;
            if (node is not ParallelTimeNode || conditions is null || conditions.Count != (isWithSlide ? 2 : 1) || conditions[0].Event is not null || conditions[0].EffectiveDelay != expected)
            {
                return null;
            }

            var click = new ClickPlan([.. conditions], []);
            if (IsEffectNode(node))
            {
                // The effect waited for the click itself; now its groups do.
                click.Groups.Add(new GroupPlan(0, [new EffectPlan((ParallelTimeNode)node, 0)]));
            }
            else if (!IsPlain(node) || !AddGroups(node, 0, click.Groups))
            {
                return null;
            }

            if (click.Groups.Count == 0 || click.Groups[0].Delay < 0)
            {
                return null;
            }

            clicks.Add(click);
        }

        return clicks;
    }

    // Adds what a container holds to the groups; the times count from the click. Nodes that follow each other in the file have to do so in time as well.
    private static bool AddGroups(TimeNode container, long offset, List<GroupPlan> groups)
    {
        foreach (TimeNode node in container.ChildrenOrNull ?? Enumerable.Empty<TimeNode>())
        {
            if (node is not ParallelTimeNode parallel || node.Timing.StartConditionsOrNull is { Count: > 1 } || (node.Timing.StartConditionsOrNull is { Count: 1 } conditions && (conditions[0].Event is not null || conditions[0].Target is not null || conditions[0].EffectiveDelay.IsIndefinite)))
            {
                return false;
            }

            if (IsEffectNode(node))
            {
                if (groups.Count == 0 || groups[^1].Delay < offset)
                {
                    groups.Add(new GroupPlan(offset, []));
                }
                else if (groups[^1].Delay > offset)
                {
                    return false;
                }

                groups[^1].Effects.Add(new EffectPlan(parallel, null));
            }
            else
            {
                long start = offset + EffectNodes.DelayOf(node);
                if (!IsPlain(node) || start > TimeValue.MaxMilliseconds || (groups.Count > 0 && groups[^1].Delay > start) || !AddGroups(node, start, groups))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool IsEffectNode(TimeNode node)
    {
        return node.Timing.NodeType is TimeNodeType.ClickEffect or TimeNodeType.WithEffect or TimeNodeType.AfterEffect;
    }

    // A container that holds what it has and does nothing else.
    private static bool IsPlain(TimeNode node)
    {
        CommonTimeNode timing = node.Timing;
        return timing.Fill == TimeNodeFill.Hold
            && timing is
            {
                PresetClass: null, PresetId: null, Duration: null, RepeatCount: null, RepeatDuration: null, Speed: null, Accelerate: null, Decelerate: null, AutoReverse: null, Restart: null,
                SyncBehavior: null, TimeFilter: null, EventFilter: null, Display: null, MasterRelation: null, Iterate: null, EndSync: null, EndConditionsOrNull: null or { Count: 0 },
            }
            && node.SubNodesOrNull is not { Count: > 0 }
            && node.PreservedOrNull is null
            && timing.NodeType is null or TimeNodeType.ClickParagraph or TimeNodeType.WithGroup or TimeNodeType.AfterGroup;
    }

    private static void Rebuild(SequenceTimeNode sequence, List<ClickPlan> clicks)
    {
        TimeNodeList children = sequence.Children;
        for (int i = children.Count - 1; i >= 0; i--)
        {
            _ = children.Remove(children[i]);
        }

        for (int i = 0; i < clicks.Count; i++)
        {
            ParallelTimeNode click = CanonicalNodes.Level(TimeValue.Zero);
            click.Timing.StartConditions.Clear();
            foreach (TimeCondition condition in clicks[i].Conditions)
            {
                click.Timing.StartConditions.Add(condition);
            }

            children.Add(click);
            for (int k = 0; k < clicks[i].Groups.Count; k++)
            {
                GroupPlan plan = clicks[i].Groups[k];
                ParallelTimeNode group = CanonicalNodes.Level(TimeValue.FromMilliseconds((uint)plan.Delay));
                click.Children.Add(group);
                for (int n = 0; n < plan.Effects.Count; n++)
                {
                    ParallelTimeNode effect = plan.Effects[n].Node;
                    EffectNodes.Detach(effect);
                    if (plan.Effects[n].Delay is { } delay)
                    {
                        effect.Timing.StartConditions.Clear();
                        effect.Timing.StartConditions.Add(new TimeCondition(delay: TimeValue.FromMilliseconds((uint)delay)));
                    }

                    // The first effect of a slide says itself whether it starts with it.
                    TimeNodeType type = n > 0 ? TimeNodeType.WithEffect
                        : k > 0 ? TimeNodeType.AfterEffect
                        : clicks[i].Conditions.Length == 1 ? TimeNodeType.ClickEffect
                        : effect.Timing.NodeType == TimeNodeType.ClickEffect ? TimeNodeType.WithEffect
                        : effect.Timing.NodeType!.Value;
                    if (effect.Timing.NodeType != type)
                    {
                        effect.Timing.NodeType = type;
                    }

                    group.Children.Add(effect);
                }
            }
        }
    }

    // What every behavior of an effect does over the same time, the effect can do. A preset of the catalog stays as PowerPoint writes it.
    private static void LiftTiming(TimeNode node)
    {
        CommonTimeNode own = node.Timing;
        if (node is not ParallelTimeNode effect || own is not { Duration: null, RepeatCount: null, RepeatDuration: null, Speed: null, Accelerate: null, Decelerate: null, AutoReverse: null, Iterate: null } || TemplateExpander.Matches(effect)
            || effect.ChildrenOrNull is not { Count: > 0 } children || children.Any(static child => child is not BehaviorNode))
        {
            return;
        }

        CommonTimeNode first = children[0].Timing;
        if (first.Duration?.Milliseconds is null
            || (first.RepeatCount is null && first.RepeatDuration is null && first.Speed is null && first.Accelerate is null && first.Decelerate is null && first.AutoReverse is null)
            || children.Any(child => EffectNodes.DelayOf(child) != 0 || !HasSameTiming(first, child.Timing)))
        {
            return;
        }

        (own.RepeatCount, own.RepeatDuration, own.Speed, own.Accelerate, own.Decelerate, own.AutoReverse) = (first.RepeatCount, first.RepeatDuration, first.Speed, first.Accelerate, first.Decelerate, first.AutoReverse);
        foreach (TimeNode child in children)
        {
            CommonTimeNode timing = child.Timing;
            (timing.RepeatCount, timing.RepeatDuration, timing.Speed, timing.Accelerate, timing.Decelerate, timing.AutoReverse) = (null, null, null, null, null, null);
        }
    }

    private static bool HasSameTiming(CommonTimeNode left, CommonTimeNode right)
    {
        return left.Duration == right.Duration && left.RepeatCount == right.RepeatCount && left.RepeatDuration == right.RepeatDuration && left.Speed == right.Speed
            && left.Accelerate == right.Accelerate && left.Decelerate == right.Decelerate && left.AutoReverse == right.AutoReverse && left.Fill == right.Fill;
    }

    private sealed record ClickPlan(TimeCondition[] Conditions, List<GroupPlan> Groups);

    private sealed record GroupPlan(long Delay, List<EffectPlan> Effects);

    // An effect, and the delay that it gets when that changes.
    private readonly record struct EffectPlan(ParallelTimeNode Node, long? Delay);
}
