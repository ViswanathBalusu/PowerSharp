// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Animation;

/// <summary>
/// Puts the effects of a sequence into click groups and groups as PowerPoint does (spec 20 section 6.2, FR-ANI-150, FR-ANI-261 to FR-ANI-263). A builder reads the effects with their triggers in
/// order; after the list, or the timing of the effects, has changed, <see cref="Apply"/> brings the levels in line with it. Levels and effects that stay keep their nodes and their IDs.
/// </summary>
internal sealed class GroupBuilder
{
    private readonly SequenceTimeNode _sequence;

    // The levels as they were: what holds each effect, and for each group what came before it.
    private readonly Dictionary<TimeNode, TimeNode> _groupOf = [];
    private readonly Dictionary<TimeNode, OldGroup> _oldGroups = [];

    /// <summary>Reads a sequence.</summary>
    /// <param name="sequence">The sequence; its structure is canonical.</param>
    public GroupBuilder(SequenceTimeNode sequence)
    {
        _sequence = sequence;
        for (int i = 0; i < sequence.Children.Count; i++)
        {
            TimeNode click = sequence.Children[i];
            TimeNode? previous = null;
            foreach (TimeNode group in click.Children)
            {
                _oldGroups.Add(group, new OldGroup(click, previous, EffectNodes.DelayOf(group), previous is null ? 0 : EffectNodes.EndOf(previous)));
                for (int k = 0; k < group.Children.Count; k++)
                {
                    TimeNode effect = group.Children[k];
                    _groupOf.Add(effect, group);
                    Entries.Add(new Entry((ParallelTimeNode)effect, TriggerOf(effect, i, previous is null, k)));
                }

                previous = group;
            }
        }
    }

    /// <summary>Gets the effects in order, with their triggers.</summary>
    public List<Entry> Entries { get; } = [];

    /// <summary>Gets the trigger that an effect has by its place (FR-ANI-141).</summary>
    /// <param name="effect">The effect.</param>
    /// <param name="click">The place of its click group in the sequence.</param>
    /// <param name="isFirstGroup">Whether its group is the first of the click group.</param>
    /// <param name="place">The place of the effect in its group.</param>
    /// <returns>The trigger.</returns>
    public static EffectTrigger TriggerOf(TimeNode effect, int click, bool isFirstGroup, int place)
    {
        if (place > 0)
        {
            return EffectTrigger.WithPrevious;
        }

        if (!isFirstGroup)
        {
            return EffectTrigger.AfterPrevious;
        }

        // Before the first effect of a sequence there is no other, so that only its type tells whether it starts by itself.
        return click > 0 ? EffectTrigger.OnClick : TriggerOf(effect);
    }

    /// <summary>Gets the trigger that the type of an effect stands for.</summary>
    /// <param name="effect">The effect.</param>
    /// <returns>The trigger.</returns>
    public static EffectTrigger TriggerOf(TimeNode effect)
    {
        return effect.Timing.NodeType switch
        {
            TimeNodeType.WithEffect => EffectTrigger.WithPrevious,
            TimeNodeType.AfterEffect => EffectTrigger.AfterPrevious,
            _ => EffectTrigger.OnClick,
        };
    }

    /// <summary>Finds the place of an effect.</summary>
    /// <param name="effect">The effect.</param>
    /// <returns>Its place in <see cref="Entries"/>, or -1.</returns>
    public int IndexOf(TimeNode effect)
    {
        return Entries.FindIndex(entry => ReferenceEquals(entry.Effect, effect));
    }

    /// <summary>Changes the sequence to what <see cref="Entries"/> has. A sequence without effects is removed.</summary>
    public void Apply()
    {
        List<List<List<Entry>>> clicks = Arrange();
        var used = new HashSet<TimeNode>(ReferenceEqualityComparer.Instance);
        var clickNodes = new List<TimeNode>();
        var groupNodes = new List<List<TimeNode>>();
        foreach (List<List<Entry>> click in clicks)
        {
            var groups = new List<TimeNode>();
            TimeNode? clickNode = null;
            foreach (List<Entry> group in click)
            {
                TimeNode? node = null;
                foreach (Entry entry in group)
                {
                    if (_groupOf.TryGetValue(entry.Effect, out TimeNode? old) && used.Add(old))
                    {
                        node = old;
                        break;
                    }
                }

                if (clickNode is null && node is not null && used.Add(_oldGroups[node].Click))
                {
                    clickNode = _oldGroups[node].Click;
                }

                groups.Add(node ?? CanonicalNodes.Level(TimeValue.Zero));
            }

            clickNodes.Add(clickNode ?? CanonicalNodes.Level(TimeValue.Indefinite));
            groupNodes.Add(groups);
        }

        Arrange(_sequence.Children, clickNodes);
        for (int i = 0; i < clicks.Count; i++)
        {
            Arrange(clickNodes[i].Children, groupNodes[i]);
            for (int k = 0; k < clicks[i].Count; k++)
            {
                Arrange(groupNodes[i][k].Children, clicks[i][k].ConvertAll(static entry => (TimeNode)entry.Effect));
                SetTypes(clicks[i][k], isFirstOfClick: k == 0);
            }

            SetStart(clickNodes[i], i, clicks[i][0][0].Trigger);
            SetDelays(groupNodes[i]);
        }

        if (clicks.Count == 0)
        {
            EffectNodes.Detach(_sequence);
        }
    }

    private List<List<List<Entry>>> Arrange()
    {
        var clicks = new List<List<List<Entry>>>();
        foreach (Entry entry in Entries)
        {
            if (clicks.Count == 0 || entry.Trigger == EffectTrigger.OnClick)
            {
                clicks.Add([[entry]]);
            }
            else if (entry.Trigger == EffectTrigger.AfterPrevious)
            {
                clicks[^1].Add([entry]);
            }
            else
            {
                clicks[^1][^1].Add(entry);
            }
        }

        return clicks;
    }

    // Makes a list hold the nodes in their order. What is there already stays in place.
    private static void Arrange(TimeNodeList list, List<TimeNode> nodes)
    {
        var wanted = new HashSet<TimeNode>(nodes, ReferenceEqualityComparer.Instance);
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(list[i]))
            {
                _ = list.Remove(list[i]);
            }
        }

        for (int i = 0; i < nodes.Count; i++)
        {
            if (i < list.Count && ReferenceEquals(list[i], nodes[i]))
            {
                continue;
            }

            EffectNodes.Detach(nodes[i]);
            list.Insert(i, nodes[i]);
        }
    }

    private static void SetTypes(List<Entry> group, bool isFirstOfClick)
    {
        for (int i = 0; i < group.Count; i++)
        {
            TimeNodeType type = i > 0 ? TimeNodeType.WithEffect
                : !isFirstOfClick ? TimeNodeType.AfterEffect
                : group[0].Trigger switch
                {
                    EffectTrigger.WithPrevious => TimeNodeType.WithEffect,
                    EffectTrigger.AfterPrevious => TimeNodeType.AfterEffect,
                    _ => TimeNodeType.ClickEffect,
                };
            if (group[i].Effect.Timing.NodeType != type)
            {
                group[i].Effect.Timing.NodeType = type;
            }
        }
    }

    // What starts a click group: a click; the start of the slide for a first effect that starts by itself; and for the first group of an interactive sequence the click that starts the sequence.
    private void SetStart(TimeNode click, int index, EffectTrigger trigger)
    {
        bool isInteractive = _sequence.Timing.NodeType == TimeNodeType.InteractiveSequence;
        TimeValue delay = isInteractive && index == 0 ? TimeValue.Zero : TimeValue.Indefinite;
        bool isWithSlide = !isInteractive && index == 0 && trigger != EffectTrigger.OnClick;
        ConditionList conditions = click.Timing.StartConditions;
        bool isSet = conditions.Count == (isWithSlide ? 2 : 1) && conditions[0].Event is null && conditions[0].EffectiveDelay == delay && (!isWithSlide || conditions[1].Event == TriggerEvent.OnBegin);
        if (isSet)
        {
            return;
        }

        conditions.Clear();
        conditions.Add(new TimeCondition(delay: delay));
        if (isWithSlide)
        {
            conditions.Add(new TimeCondition(TriggerEvent.OnBegin, TimeValue.Zero, new TimeNodeReference(_sequence.Timing.Id)));
        }
    }

    // A group starts when the one before it ends. Where the file has another time between two groups, that stays, and moves by what the first of them got longer or shorter.
    private void SetDelays(List<TimeNode> groups)
    {
        long delay = 0;
        for (int i = 0; i < groups.Count; i++)
        {
            bool isOld = _oldGroups.TryGetValue(groups[i], out OldGroup old);
            if (i == 0)
            {
                delay = isOld && old.Previous is null ? old.Delay : 0;
            }
            else
            {
                long end = EffectNodes.EndOf(groups[i - 1]);
                delay += isOld && ReferenceEquals(old.Previous, groups[i - 1]) ? Math.Max(0, old.Delay - _oldGroups[old.Previous].Delay + end - old.PreviousEnd) : end;
            }

            EffectNodes.SetDelay(groups[i], delay);
        }
    }

    /// <summary>An effect with its trigger.</summary>
    /// <param name="Effect">The effect.</param>
    /// <param name="Trigger">The trigger.</param>
    internal readonly record struct Entry(ParallelTimeNode Effect, EffectTrigger Trigger);

    private readonly record struct OldGroup(TimeNode Click, TimeNode? Previous, long Delay, long PreviousEnd);
}
