// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PowerSharp.Animation;

/// <content>The settled states of the steps and their events.</content>
public sealed partial class SlideTimeline
{
    // A sound in an effect that repeats without an end is not listed for ever.
    private const int MaxRepeatedEvents = 1000;

    /// <summary>
    /// Gets the state in which each step settles, from step 0 to <see cref="ClickCount"/>, so that a static export can draw one page per click (FR-ANI-589). An effect without an end is shown as it is 10 seconds after it started. Each
    /// state is evaluated when it is read.
    /// </summary>
    /// <returns>The states.</returns>
    /// <exception cref="InvalidOperationException">The presentation was changed; reading a state later throws it too.</exception>
    public IReadOnlyList<SlideAnimationState> GetStepStates()
    {
        Check();
        return new StepStates(this);
    }

    /// <summary>Gets the sounds, media commands and verbs that a step starts (FR-ANI-420, FR-ANI-585), in the order of their times. PowerSharp does not play or run them.</summary>
    /// <param name="step">The step, from 0 to <see cref="ClickCount"/>.</param>
    /// <returns>The events.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="step"/> is not a step.</exception>
    /// <exception cref="InvalidOperationException">The presentation was changed.</exception>
    public IReadOnlyList<TimelineEvent> GetEvents(int step)
    {
        Check(step);
        List<(double Time, TimeGraphNode Node)> found = [];
        double start = _schedule.Steps[step].Start;
        foreach (TimelineRun run in _schedule.Runs)
        {
            if (run.BeginStep == step)
            {
                double end = run.EndStep <= step ? run.End : run.PlannedEnd;
                Find(_graph.Nodes[run.Node], run.Begin - start, end - run.Begin, 1, found);
            }
        }

        // The sort is stable: what starts at the same time stays in the order in which it was found.
        var events = new TimelineEvent[found.Count];
        int[] order = new int[found.Count];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        Array.Sort(order, (left, right) => found[left].Time.CompareTo(found[right].Time) is not 0 and var difference ? difference : left.CompareTo(right));
        for (int i = 0; i < order.Length; i++)
        {
            (double time, TimeGraphNode node) = found[order[i]];
            events[i] = node.Event!.At(node, step, time);
        }

        return Array.AsReadOnly(events);
    }

    // Adds the event of a node, and those in the passes of a container that has a time of its own. Passes that run back and accelerated passes give the times of an even pass.
    private void Find(TimeGraphNode node, double begin, double length, double speed, List<(double Time, TimeGraphNode Node)> found)
    {
        if (node.Event is not null)
        {
            found.Add((begin, node));
        }

        if (node.OwnSchedule is not { } own || !Array.Exists(_graph.Nodes[(node.Index + 1)..node.End], static inner => inner.Event is not null))
        {
            return;
        }

        double inner = speed * Math.Abs(node.Speed);
        double pass = DurationResolver.Simple(node) * (node.AutoReverse ? 2 : 1) / inner;
        for (int i = 0; i < MaxRepeatedEvents && (i == 0 || i * pass < length); i++)
        {
            foreach (TimelineRun run in own.Runs)
            {
                // The first run is that of the container itself.
                double time = (i * pass) + (run.Begin / inner);
                if (run.Node != node.Index && (time < length || length == 0))
                {
                    Find(_graph.Nodes[run.Node], begin + time, Math.Min(length - time, (run.End - run.Begin) / inner), inner, found);
                }
            }

            if (!(pass > 0) || double.IsInfinity(pass) || found.Count > MaxRepeatedEvents)
            {
                break;
            }
        }
    }

    private sealed class StepStates(SlideTimeline timeline) : IReadOnlyList<SlideAnimationState>
    {
        public int Count => timeline.ClickCount + 1;

        public SlideAnimationState this[int index]
        {
            get
            {
                timeline.Check(index);
                var settled = TimelineTime.ToTimeSpan(SettledAfter(timeline._schedule.Steps[index], DefaultIndefiniteCap.TotalMilliseconds));
                return timeline.EvaluateAt(timeline._schedule, new TimelinePosition(index, settled), null);
            }
        }

        public IEnumerator<SlideAnimationState> GetEnumerator()
        {
            for (int i = 0; i < Count; i++)
            {
                yield return this[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
