// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>Creates the sequences and the levels of a timing as PowerPoint writes them (spec 20 section 6.2, FR-ANI-261 to FR-ANI-264).</summary>
internal static class CanonicalNodes
{
    /// <summary>Finds the main sequence.</summary>
    /// <param name="timing">The timing.</param>
    /// <returns>The sequence, or <see langword="null"/>.</returns>
    public static SequenceTimeNode? FindMainSequence(SlideTiming timing)
    {
        foreach (TimeNode node in timing.RootOrNull?.ChildrenOrNull is { } children ? children : (System.Collections.Generic.IEnumerable<TimeNode>)[])
        {
            if (node is SequenceTimeNode { Timing.NodeType: TimeNodeType.MainSequence } sequence)
            {
                return sequence;
            }
        }

        return null;
    }

    /// <summary>Finds the sequence that a click on a shape starts.</summary>
    /// <param name="timing">The timing.</param>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <returns>The sequence, or <see langword="null"/>.</returns>
    public static SequenceTimeNode? FindInteractiveSequence(SlideTiming timing, uint shapeId)
    {
        return FindInteractiveSequence(timing, ClickOn(shapeId));
    }

    /// <summary>Finds the sequence that a condition starts.</summary>
    /// <param name="timing">The timing.</param>
    /// <param name="trigger">The condition: a click on a shape, or a bookmark.</param>
    /// <returns>The sequence, or <see langword="null"/>.</returns>
    public static SequenceTimeNode? FindInteractiveSequence(SlideTiming timing, TimeCondition trigger)
    {
        foreach (TimeNode node in timing.RootOrNull?.ChildrenOrNull is { } children ? children : (System.Collections.Generic.IEnumerable<TimeNode>)[])
        {
            if (node is SequenceTimeNode { Timing.NodeType: TimeNodeType.InteractiveSequence } sequence && TriggerOf(sequence) is { } own && own.Event == trigger.Event && Equals(own.Target, trigger.Target))
            {
                return sequence;
            }
        }

        return null;
    }

    /// <summary>Gets the condition that starts an interactive sequence.</summary>
    /// <param name="sequence">The sequence.</param>
    /// <returns>The condition, or <see langword="null"/>.</returns>
    public static TimeCondition? TriggerOf(SequenceTimeNode sequence)
    {
        foreach (TimeCondition condition in sequence.Timing.StartConditionsOrNull is { } conditions ? conditions : (System.Collections.Generic.IEnumerable<TimeCondition>)[])
        {
            if (condition is { Event: TriggerEvent.OnClick or TriggerEvent.OnMediaBookmark, Target: ElementReference })
            {
                return condition;
            }
        }

        return null;
    }

    /// <summary>Creates the condition of a click on a shape.</summary>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <returns>The condition.</returns>
    public static TimeCondition ClickOn(uint shapeId)
    {
        return new TimeCondition(TriggerEvent.OnClick, TimeValue.Zero, ElementReference.ForShape(shapeId));
    }

    /// <summary>Gets the main sequence, and creates it as the first node of the root when there is none.</summary>
    /// <param name="timing">The timing.</param>
    /// <returns>The sequence.</returns>
    public static SequenceTimeNode MainSequence(SlideTiming timing)
    {
        if (FindMainSequence(timing) is { } existing)
        {
            return existing;
        }

        var sequence = new SequenceTimeNode { Concurrent = true, NextAction = NextAction.Seek };
        sequence.Timing.Duration = TimeValue.Indefinite;
        sequence.Timing.NodeType = TimeNodeType.MainSequence;
        sequence.PreviousConditions.Add(new TimeCondition(TriggerEvent.OnPrevious, TimeValue.Zero, ElementReference.ForSlide()));
        sequence.NextConditions.Add(new TimeCondition(TriggerEvent.OnNext, TimeValue.Zero, ElementReference.ForSlide()));
        timing.Root.Children.Insert(0, sequence);
        return sequence;
    }

    /// <summary>Gets the sequence that a click on a shape starts, and creates it as the last node of the root when there is none.</summary>
    /// <param name="timing">The timing.</param>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <returns>The sequence.</returns>
    public static SequenceTimeNode InteractiveSequence(SlideTiming timing, uint shapeId)
    {
        return InteractiveSequence(timing, ClickOn(shapeId));
    }

    /// <summary>Gets the sequence that a condition starts, and creates it as the last node of the root when there is none.</summary>
    /// <param name="timing">The timing.</param>
    /// <param name="trigger">The condition: a click on a shape, or a bookmark.</param>
    /// <returns>The sequence.</returns>
    public static SequenceTimeNode InteractiveSequence(SlideTiming timing, TimeCondition trigger)
    {
        if (FindInteractiveSequence(timing, trigger) is { } existing)
        {
            return existing;
        }

        var sequence = new SequenceTimeNode { Concurrent = true, NextAction = NextAction.Seek };
        sequence.Timing.Restart = TimeNodeRestart.WhenNotActive;
        sequence.Timing.Fill = TimeNodeFill.Hold;
        sequence.Timing.EventFilter = "cancelBubble";
        sequence.Timing.NodeType = TimeNodeType.InteractiveSequence;
        sequence.Timing.StartConditions.Add(trigger);
        sequence.Timing.EndSync = new TimeCondition(TriggerEvent.End, TimeValue.Zero, new RuntimeNodeReference(RuntimeNode.All));
        sequence.NextConditions.Add(trigger);
        timing.Root.Children.Add(sequence);
        return sequence;
    }

    /// <summary>Puts an effect into a click group of its own.</summary>
    /// <param name="sequence">The sequence.</param>
    /// <param name="index">The place of the click group.</param>
    /// <param name="effect">The effect. Its node type is set.</param>
    public static void InsertClickGroup(SequenceTimeNode sequence, int index, ParallelTimeNode effect)
    {
        // The click that starts an interactive sequence starts its first click group as well; the others wait for a click.
        bool isStarted = sequence.Timing.NodeType == TimeNodeType.InteractiveSequence && index == 0;
        if (isStarted && sequence.Children.Count > 0)
        {
            sequence.Children[0].Timing.StartConditions.Replace(0, new TimeCondition(delay: TimeValue.Indefinite));
        }

        effect.Timing.NodeType = TimeNodeType.ClickEffect;
        sequence.Children.Insert(index, Level(isStarted ? TimeValue.Zero : TimeValue.Indefinite, Level(TimeValue.Zero, effect)));
    }

    /// <summary>Lets an effect start by itself: after the last effect of the click group before a place, or with the slide when there is none (FR-ANI-263).</summary>
    /// <param name="sequence">The main sequence.</param>
    /// <param name="index">The place of the click group that would come next.</param>
    /// <param name="effect">The effect. Its node type is set.</param>
    public static void InsertAfter(SequenceTimeNode sequence, int index, ParallelTimeNode effect)
    {
        effect.Timing.NodeType = TimeNodeType.AfterEffect;
        if (index == 0)
        {
            ParallelTimeNode first = Level(TimeValue.Indefinite, Level(TimeValue.Zero, effect));
            first.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnBegin, TimeValue.Zero, new TimeNodeReference(sequence.Timing.Id)));
            sequence.Children.Insert(0, first);
            return;
        }

        TimeNodeList groups = sequence.Children[index - 1].Timing.Children;
        long delay = groups.Count == 0 ? 0 : EffectNodes.DelayOf(groups[^1]) + EffectNodes.EndOf(groups[^1]);
        groups.Add(Level(TimeValue.FromMilliseconds((uint)System.Math.Min(delay, TimeValue.MaxMilliseconds)), effect));
    }

    /// <summary>Creates the effect that sends a command to a sound or a video.</summary>
    /// <param name="shapeId">The ID of the frame.</param>
    /// <param name="presetId">The preset: 1 plays, 2 pauses and goes on, 3 stops.</param>
    /// <param name="command">The command.</param>
    /// <param name="duration">What the command takes.</param>
    /// <returns>The effect, without a place.</returns>
    public static ParallelTimeNode MediaCall(uint shapeId, int presetId, string command, TimeValue duration)
    {
        var effect = new ParallelTimeNode();
        effect.Timing.PresetId = presetId;
        effect.Timing.PresetClass = EffectClass.MediaCall;
        effect.Timing.PresetSubtype = 0;
        effect.Timing.Fill = TimeNodeFill.Hold;
        effect.Timing.StartConditions.Add(new TimeCondition(delay: TimeValue.Zero));
        var call = new CommandBehavior { Kind = CommandKind.Call, Command = command, Target = new ShapeTarget(shapeId) };
        call.Timing.Duration = duration;
        call.Timing.Fill = TimeNodeFill.Hold;
        effect.Children.Add(call);
        return effect;
    }

    /// <summary>Creates the node that plays a sound or a video, as PowerPoint writes it for new media: at 80% of the volume.</summary>
    /// <param name="kind">Whether it is a sound or a video.</param>
    /// <param name="shapeId">The ID of the frame.</param>
    /// <returns>The node, without a place.</returns>
    public static MediaTimeNode Media(MediaNodeKind kind, uint shapeId)
    {
        var media = new MediaTimeNode(kind) { Volume = Ratio.FromPercent(80), Target = new ShapeTarget(shapeId) };
        media.Timing.Fill = TimeNodeFill.Hold;
        media.Timing.Display = false;
        media.Timing.StartConditions.Add(new TimeCondition(delay: TimeValue.Indefinite));
        if (kind == MediaNodeKind.Audio)
        {
            media.Timing.EndConditions.Add(new TimeCondition(TriggerEvent.OnStopAudio, TimeValue.Zero, ElementReference.ForSlide()));
        }

        return media;
    }

    /// <summary>Creates an empty click group or group.</summary>
    /// <param name="delay">When it starts.</param>
    /// <returns>The node, without a place.</returns>
    public static ParallelTimeNode Level(TimeValue delay)
    {
        var level = new ParallelTimeNode();
        level.Timing.Fill = TimeNodeFill.Hold;
        level.Timing.StartConditions.Add(new TimeCondition(delay: delay));
        return level;
    }

    private static ParallelTimeNode Level(TimeValue delay, ParallelTimeNode content)
    {
        ParallelTimeNode level = Level(delay);
        level.Children.Add(content);
        return level;
    }
}
