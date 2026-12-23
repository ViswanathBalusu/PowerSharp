// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Animation;

/// <summary>Collects the behaviors that have a value at a moment, from the root down: each container gives its children its own time and keeps or drops them after its end (FR-ANI-409).</summary>
/// <param name="graph">The graph.</param>
/// <param name="contributions">Gets the behaviors.</param>
/// <param name="running">Gets the effects of the slide that run.</param>
internal readonly struct TimelineWalker(TimeGraph graph, List<Contribution> contributions, List<int> running)
{
    private const int PassStep = 397;

    /// <summary>Collects the behaviors of a slide.</summary>
    /// <param name="schedule">The schedule of the slide.</param>
    /// <param name="step">The number of clicks.</param>
    /// <param name="time">The time since the start of the slide.</param>
    public void Walk(TimelineSchedule schedule, int step, double time)
    {
        if (graph.Nodes.Length == 0)
        {
            return;
        }

        Visit(new Scope(schedule, step, 0, -1, time, IsDropped: false), 0, -1, time, isDropped: false);
        AttributeSandwich.Sort(contributions, 0);
    }

    private void Visit(in Scope scope, int index, int after, double time, bool isDropped)
    {
        TimelineSchedule schedule = scope.Schedule;
        int run = schedule.Find(index, scope.Step, time, after);
        if (run < 0)
        {
            return;
        }

        TimeGraphNode node = graph.Nodes[index];
        double begin = schedule.Runs[run].Begin;
        double end = schedule.EndOf(run, scope.Step);
        bool isEnded = time >= end;

        double at = isEnded ? end : time;
        double elapsed = isEnded ? schedule.LengthOf(run, scope.Step) : time - begin;
        isDropped = isEnded && FillResolver.OutlivesContainer(node.Fill) ? false : isDropped || (isEnded && !FillResolver.Keeps(node.Fill));
        if (node.Effect >= 0 && !isEnded && scope.Part < 0 && scope.Pass == 0 && graph.Effects[node.Effect].Node == index)
        {
            running.Add(node.Effect);
        }

        foreach (int sub in node.SubNodes)
        {
            Visit(in scope, sub, run, scope.Time, scope.IsDropped);
        }

        if (isDropped && !node.HasTransitionFill)
        {
            return;
        }

        if (!node.IsContainer)
        {
            if (node.Program is not null && !isDropped)
            {
                LocalTime local = TimeFilter.Map(node, node.Duration, elapsed, isEnded);
                contributions.Add(new Contribution(index, run, local.Progress, local.Iteration, Combine(scope.Pass, local.Iteration), scope.Part, isEnded));
            }

            return;
        }

        if (node.OwnSchedule is not { } own)
        {
            // What follows an effect in a sequence, such as its dimming, lives as long as the sequence.
            Scope inner = node.Kind == TimeGraphKind.Sequence ? scope with { Time = at, IsDropped = isDropped } : scope;
            foreach (int child in node.Children)
            {
                Visit(in inner, child, run, at, isDropped);
            }

            return;
        }

        int from = contributions.Count;
        double single = DurationResolver.SinglePart(node);
        LocalTime pass = TimeFilter.Map(node, DurationResolver.Simple(node), elapsed, isEnded);
        int number = Combine(scope.Pass, pass.Iteration);
        if (node.Iteration is { } plan)
        {
            for (int part = 0; part < plan.Ranges.Count; part++)
            {
                double local = pass.Time - plan.BeginOf(part, single);
                if (local >= 0)
                {
                    VisitPass(node, own, Math.Min(local, single), number, part, isDropped);
                }
            }
        }
        else
        {
            VisitPass(node, own, pass.Time, number, scope.Part, isDropped);
        }

        // Everything in the pass lies where the node lies.
        for (int i = from; i < contributions.Count; i++)
        {
            contributions[i] = contributions[i] with { Order = run };
        }
    }

    private static int Combine(int pass, int iteration)
    {
        return unchecked((pass * PassStep) + iteration);
    }

    private void VisitPass(TimeGraphNode node, TimelineSchedule schedule, double time, int pass, int part, bool isDropped)
    {
        int from = contributions.Count;
        var scope = new Scope(schedule, int.MaxValue - 1, pass, part, time, isDropped);
        foreach (int child in node.Children)
        {
            Visit(in scope, child, 0, time, isDropped);
        }

        AttributeSandwich.Sort(contributions, from);
    }

    /// <summary>What the nodes of one schedule share.</summary>
    /// <param name="Schedule">The schedule.</param>
    /// <param name="Step">The number of clicks.</param>
    /// <param name="Pass">The number of the pass of the containers around.</param>
    /// <param name="Part">The part of the iterated text, or -1.</param>
    /// <param name="Time">The time of the sequence around, which sub nodes live in.</param>
    /// <param name="IsDropped">Whether that sequence is dropped.</param>
    private readonly record struct Scope(TimelineSchedule Schedule, int Step, int Pass, int Part, double Time, bool IsDropped);
}
