// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;

namespace PowerSharp.Animation;

/// <summary>What an effect changes: a shape, the shape without its text, a range of its text or a part of its chart or diagram.</summary>
/// <param name="ShapeId">The ID of the shape.</param>
/// <param name="Part">The part.</param>
/// <param name="Start">The start of a text range in the text of the shape.</param>
/// <param name="Length">The length of a text range.</param>
internal readonly record struct EffectPart(uint ShapeId, AnimatedPart Part, int Start = 0, int Length = 0);

/// <summary>One run of an effect in a show, for exports that play it themselves (FR-WEB-162). Times are milliseconds.</summary>
/// <param name="NodeId">The ID of the time node of the effect.</param>
/// <param name="Class">The class of the effect, or <see langword="null"/>.</param>
/// <param name="PresetId">The number of its preset, or <see langword="null"/>.</param>
/// <param name="Reference">The ref of the effect, or <see langword="null"/>.</param>
/// <param name="Step">The click step in which it starts.</param>
/// <param name="Begin">When it starts, since the start of the step.</param>
/// <param name="Duration">How long it runs with all its passes; infinity without an end.</param>
/// <param name="Pass">How long one pass takes, there and back for one that reverses; of an effect without an end, the pass that repeats.</param>
/// <param name="RepeatCount">How often it runs; infinity without an end.</param>
/// <param name="AutoReverse">Whether each pass runs back.</param>
/// <param name="Restart">When it may start again.</param>
/// <param name="Fill">What stays after the end.</param>
/// <param name="Changes">What kinds of change it makes.</param>
/// <param name="EndStep">The click step in which it ended; that of a run that goes on is after the last step.</param>
/// <param name="Parts">What it changes.</param>
internal sealed record EffectRun(
    uint NodeId, EffectClass? Class, int? PresetId, ElementRef? Reference, int Step, double Begin, double Duration, double Pass, double RepeatCount, bool AutoReverse, TimeNodeRestart Restart, TimeNodeFill Fill, VisualChange Changes, int EndStep, IReadOnlyList<EffectPart> Parts);

/// <content>The runs of the effects.</content>
public sealed partial class SlideTimeline
{
    /// <summary>Gets the shapes whose clicks start or move on effects, in the order of the file.</summary>
    internal IReadOnlyList<uint> TriggerShapes => [.. _graph.TriggerSequences.SelectMany(index => _graph.Nodes[index].Next)
        .Concat(_graph.Triggers.Where(static trigger => !trigger.Listener.IsEnd).Select(static trigger => trigger.Condition))
        .Where(static condition => condition.Event == TimeGraphEvent.Shape).Select(static condition => condition.ShapeId).Distinct()];

    /// <summary>Gets the parts that are hidden before anything ran.</summary>
    internal IReadOnlyList<EffectPart> InitiallyHidden => [.. _graph.Slots.Where(static slot => !slot.IsInitiallyVisible).Select(ToPart)];

    /// <summary>Gets when everything of a step that has an end is over, since the start of the step in milliseconds.</summary>
    internal double GetSettled(int step)
    {
        Check(step);
        return Math.Max(0, _schedule.Steps[step].Settled - _schedule.Steps[step].Start);
    }

    /// <summary>Gets the runs of the effects in the order in which they start.</summary>
    /// <param name="input">What the viewer does, or <see langword="null"/>.</param>
    internal IReadOnlyList<EffectRun> GetEffectRuns(TimelineInput? input = null)
    {
        Check();
        TimelineSchedule schedule = ScheduleOf(input, 0, TimeSpan.Zero);
        var runs = new List<EffectRun>();
        foreach (TimelineRun run in schedule.Runs)
        {
            TimeGraphNode node = _graph.Nodes[run.Node];
            if (node.Effect < 0 || _graph.Effects[node.Effect] is not { } effect || effect.Node != run.Node)
            {
                continue;
            }

            // An effect whose length is that of its behaviors plans no end; it has one when it was over before the next click.
            double end = run.EndStep <= run.BeginStep ? run.End : run.PlannedEnd;
            double duration = Math.Max(0, end - run.Begin);
            bool isEndless = double.IsInfinity(duration);
            TimeGraphNode pass = isEndless ? FindEndless(node) : node;
            runs.Add(new EffectRun(
                node.Id,
                effect.Class,
                effect.PresetId,
                effect.Reference,
                run.BeginStep,
                run.Begin - schedule.Steps[run.BeginStep].Start,
                duration,
                DurationResolver.Simple(pass) * (pass.AutoReverse ? 2 : 1) / Math.Abs(pass.Speed),
                isEndless ? double.PositiveInfinity : node.HasRepeatCount && node.RepeatCount > 0 ? node.RepeatCount : 1,
                pass.AutoReverse,
                node.Restart,
                node.Fill,
                ChangesOf(node),
                double.IsInfinity(run.End) ? int.MaxValue : run.EndStep,
                PartsOf(node)));
        }

        return runs;
    }

    // The node inside an effect that repeats without an end.
    private TimeGraphNode FindEndless(TimeGraphNode effect)
    {
        for (int i = effect.Index; i < effect.End; i++)
        {
            TimeGraphNode node = _graph.Nodes[i];
            if (double.IsPositiveInfinity(node.RepeatCount) || double.IsPositiveInfinity(node.RepeatDuration))
            {
                return node;
            }
        }

        return effect;
    }

    private static EffectPart ToPart(Slot slot)
    {
        return new EffectPart(slot.ShapeId, PartOf(slot), slot.Start, slot.Length);
    }

    private VisualChange ChangesOf(TimeGraphNode effect)
    {
        VisualChange changes = VisualChange.None;
        for (int i = effect.Index; i < effect.End; i++)
        {
            changes |= _graph.Nodes[i].Program?.Change ?? VisualChange.None;
        }

        return changes;
    }

    private EffectPart[] PartsOf(TimeGraphNode effect)
    {
        var slots = new SortedSet<int>();
        for (int i = effect.Index; i < effect.End; i++)
        {
            TimeGraphNode node = _graph.Nodes[i];
            if (node.Iteration is { } plan)
            {
                foreach (TargetSlots part in plan.Parts)
                {
                    Add(part);
                }
            }
            else if (node.Program is not null && node.PlanNode < 0)
            {
                Add(node.Slots);
            }
        }

        return [.. slots.Select(index => _graph.Slots[index]).Select(ToPart)];

        void Add(TargetSlots part)
        {
            for (int k = 0; k < part.Count; k++)
            {
                _ = slots.Add(part.First + k);
            }

            if (part.Background >= 0)
            {
                _ = slots.Add(part.Background);
            }
        }
    }
}
