// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;

namespace PowerSharp.Animation;

/// <summary>What <see cref="TimelineOptions.ReducedMotion"/> did with an effect.</summary>
public enum ReducedMotionKind
{
    /// <summary>An entrance or exit that moves, scales, turns or wipes became a fade of the same duration.</summary>
    ReplacedByFade,

    /// <summary>The motion of an emphasis was left out; what it does with colors and opacity stays.</summary>
    MotionRemoved,

    /// <summary>The target of a motion path goes to the end of the path at once.</summary>
    JumpsToEnd,

    /// <summary>A flashing effect flashes at most three times per second.</summary>
    FlashingSlowed,

    /// <summary>A flashing that cannot be slowed within its time was left out.</summary>
    FlashingRemoved,
}

/// <summary>A change that <see cref="TimelineOptions.ReducedMotion"/> made. The record is immutable.</summary>
/// <param name="Kind">What was done.</param>
/// <param name="TimeNodeId">The ID of the time node of the effect.</param>
/// <param name="ShapeId">The ID of the shape, or <see langword="null"/>.</param>
/// <param name="Effect">The ref of the effect, or <see langword="null"/> when its node has no ID.</param>
public sealed record ReducedMotionSubstitution(ReducedMotionKind Kind, uint TimeNodeId, uint? ShapeId, ElementRef? Effect);

/// <summary>Everything that <see cref="TimelineOptions.ReducedMotion"/> changed on a slide (FR-ANI-587). The record is immutable.</summary>
/// <param name="Substitutions">The changes in the order of the effects.</param>
/// <param name="FadesTransition">Whether the transition of the slide is to be drawn as a fade, because it is not a fade, a cut or a dissolve.</param>
public sealed record ReducedMotionReport(IReadOnlyList<ReducedMotionSubstitution> Substitutions, bool FadesTransition);

/// <summary>Takes the motion out of a graph before it is scheduled.</summary>
internal static class ReducedMotion
{
    // Three flashes per second (WCAG 2.2, 2.3.1).
    private const double ShortestFlash = 1000 / 3.0;

    /// <summary>Changes the programs and the repeats of a graph.</summary>
    /// <param name="graph">The graph; its programs are compiled and its schedules are not.</param>
    /// <returns>What was changed.</returns>
    public static List<ReducedMotionSubstitution> Apply(TimeGraph graph)
    {
        List<ReducedMotionSubstitution> changes = [];
        foreach (TimeGraphEffect effect in graph.Effects)
        {
            TimeGraphNode root = graph.Nodes[effect.Node];
            ReadOnlySpan<TimeGraphNode> nodes = graph.Nodes.AsSpan(effect.Node, root.End - effect.Node);
            if (TakeMotion(effect, nodes) is { } motion)
            {
                Add(motion);
            }

            if (SlowFlashing(graph, nodes) is { } flashing)
            {
                Add(flashing);
            }

            void Add(ReducedMotionKind kind)
            {
                changes.Add(new ReducedMotionSubstitution(kind, root.Id, effect.ShapeId, effect.Reference));
            }
        }

        return changes;
    }

    private static ReducedMotionKind? TakeMotion(TimeGraphEffect effect, ReadOnlySpan<TimeGraphNode> nodes)
    {
        const VisualChange Moving = VisualChange.Motion | VisualChange.Wipe;
        VisualChange change = VisualChange.None;
        foreach (TimeGraphNode node in nodes)
        {
            change |= node.Program?.Change ?? VisualChange.None;
        }

        if ((change & Moving) == 0)
        {
            return null;
        }

        bool comesOrGoes = effect.Class is EffectClass.Entrance or EffectClass.Exit;
        foreach (TimeGraphNode node in nodes)
        {
            if (node.Program is not { } program || (program.Change & (comesOrGoes ? Moving | VisualChange.Fade : Moving)) == 0)
            {
                continue;
            }

            node.Program = effect.Class == EffectClass.MotionPath && program is MotionProgram ? new EndProgram(program) : null;
        }

        if (comesOrGoes)
        {
            // The compiler left a node of the length of the effect for the fade.
            foreach (TimeGraphNode node in nodes)
            {
                if (node is { IsFadePlace: true, Key: not null, Duration: > 0 } && node.Parent == effect.Node)
                {
                    node.Program = new FilterProgram(FilterKind.Fade, null, null, effect.Class == EffectClass.Exit, null, null);
                }
            }

            return ReducedMotionKind.ReplacedByFade;
        }

        return effect.Class == EffectClass.MotionPath ? ReducedMotionKind.JumpsToEnd : ReducedMotionKind.MotionRemoved;
    }

    private static ReducedMotionKind? SlowFlashing(TimeGraph graph, ReadOnlySpan<TimeGraphNode> nodes)
    {
        ReducedMotionKind? kind = null;
        foreach (TimeGraphNode node in nodes)
        {
            if (node.Program is not { } program || (program.Change & (VisualChange.Visibility | VisualChange.Fade | VisualChange.Look)) == 0)
            {
                continue;
            }

            int turns = program switch
            {
                TextProgram text => text.Turns,
                NumberProgram number => number.Turns,
                _ => 0,
            };

            // Within one pass: there and back is a flash.
            double flashes = Math.Max((turns + 1) / 2, node.AutoReverse ? 1 : 0);
            double pass = node.Duration * (node.AutoReverse ? 2 : 1) / Math.Abs(node.Speed);
            if (flashes > 1 && pass / flashes < ShortestFlash)
            {
                node.Program = null;
                kind = ReducedMotionKind.FlashingRemoved;
                continue;
            }

            for (int index = node.Index; index >= nodes[0].Index; index = graph.Nodes[index].Parent)
            {
                TimeGraphNode repeated = graph.Nodes[index];
                double once = PassOf(graph, repeated) / Math.Abs(repeated.Speed);
                bool repeats = (repeated.HasRepeatCount && repeated.RepeatCount > 1) || !double.IsNaN(repeated.RepeatDuration);
                double active = DurationResolver.Active(repeated, PassOf(graph, repeated) / (repeated.AutoReverse ? 2 : 1));
                if (!repeats || !(once > 0) || once >= ShortestFlash || active <= once || IsPlain(program, repeated, node))
                {
                    continue;
                }

                // The same time with fewer passes.
                double speed = repeated.Speed * once / ShortestFlash;
                repeated.RepeatDuration = active * Math.Abs(speed);
                repeated.Speed = speed;
                kind ??= ReducedMotionKind.FlashingSlowed;
            }
        }

        return kind;
    }

    // One value that never changes does not flash, however often it is set.
    private static bool IsPlain(BehaviorProgram program, TimeGraphNode repeated, TimeGraphNode node)
    {
        return program.IsConstant && repeated.Index == node.Index;
    }

    private static double PassOf(TimeGraph graph, TimeGraphNode node)
    {
        double once = node.Duration;
        if (double.IsNaN(once))
        {
            once = 0;
            foreach (int child in node.Children)
            {
                TimeGraphNode inner = graph.Nodes[child];
                double begin = BeginResolver.Earliest(inner.Begin, 0);
                once = Math.Max(once, (double.IsInfinity(begin) ? 0 : begin) + DurationResolver.Active(inner, PassOf(graph, inner) / (inner.AutoReverse ? 2 : 1)));
            }
        }

        return node.AutoReverse ? once * 2 : once;
    }

    /// <summary>A program that is at its end from the start.</summary>
    /// <param name="inner">The program.</param>
    private sealed class EndProgram(BehaviorProgram inner) : BehaviorProgram
    {
        /// <inheritdoc/>
        public override bool IsConstant => true;

        /// <inheritdoc/>
        public override VisualChange Change => VisualChange.Visibility;

        /// <inheritdoc/>
        public override void Apply(ref SlotValues values, Slot slot, in BehaviorMoment moment)
        {
            inner.Apply(ref values, slot, moment with { Progress = 1 });
        }
    }
}
