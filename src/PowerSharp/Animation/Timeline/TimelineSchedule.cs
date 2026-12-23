// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>One time that a node ran.</summary>
internal struct TimelineRun
{
    /// <summary>The index of the node.</summary>
    public int Node;

    /// <summary>When it started.</summary>
    public double Begin;

    /// <summary>When it would end if no click came.</summary>
    public double PlannedEnd;

    /// <summary>When it ended, infinity while it goes on.</summary>
    public double End;

    /// <summary>How much of its own time was over when it ended. A click that took it to its end leaves less between <see cref="Begin"/> and <see cref="End"/>.</summary>
    public double Elapsed;

    /// <summary>The number of clicks when it started.</summary>
    public int BeginStep;

    /// <summary>The number of clicks when it ended.</summary>
    public int EndStep;

    /// <summary>When its master started again, which takes it back.</summary>
    public double Cleared;

    /// <summary>The number of clicks when its master started again.</summary>
    public int ClearedStep;

    /// <summary>The run of the same node before this one, or -1.</summary>
    public int Previous;
}

/// <summary>A click step of a schedule. Times are counted from the start of the slide.</summary>
/// <param name="Start">When the click came.</param>
/// <param name="Settled">When the last thing that has an end was over.</param>
/// <param name="EndlessBegin">When the last thing without an end started, or -1 when everything ends.</param>
internal readonly record struct TimelineStep(double Start, double Settled, double EndlessBegin);

/// <summary>When the nodes of a scope run: of the slide with its clicks, or of one pass of a container whose passes have a time of their own. It is not changed after it was made.</summary>
internal sealed class TimelineSchedule
{
    private readonly TimelineRun[] _runs;
    private readonly int[] _last;
    private readonly int _first;

    /// <summary>Initializes a schedule.</summary>
    /// <param name="runs">The runs in the order in which they started.</param>
    /// <param name="last">The last run of each node.</param>
    /// <param name="first">The index of the node that <paramref name="last"/> starts with.</param>
    /// <param name="steps">The click steps.</param>
    /// <param name="wasCut">Whether the work limit stopped the schedule.</param>
    public TimelineSchedule(TimelineRun[] runs, int[] last, int first, TimelineStep[] steps, bool wasCut)
    {
        _runs = runs;
        _last = last;
        _first = first;
        Steps = steps;
        WasCut = wasCut;
        Duration = runs.Length == 0 ? 0 : runs[0].End;
    }

    /// <summary>Gets how long the scope takes; infinity when it has no end.</summary>
    public double Duration { get; }

    /// <summary>Gets the click steps.</summary>
    public TimelineStep[] Steps { get; }

    /// <summary>Gets whether nodes that start each other again and again were cut off.</summary>
    public bool WasCut { get; }

    /// <summary>Gets the runs in the order in which they started.</summary>
    public ReadOnlySpan<TimelineRun> Runs => _runs;

    /// <summary>Finds the run that counts for a node at a time.</summary>
    /// <param name="node">The index of the node.</param>
    /// <param name="step">The number of clicks.</param>
    /// <param name="time">The time.</param>
    /// <param name="after">The run of the container; an older run belongs to an earlier start of it.</param>
    /// <returns>The index of the run, or -1 when the node has not started or was taken back.</returns>
    public int Find(int node, int step, double time, int after)
    {
        int run = _last[node - _first];
        while (run > after && (_runs[run].BeginStep > step || _runs[run].Begin > time))
        {
            run = _runs[run].Previous;
        }

        return run <= after || (_runs[run].ClearedStep <= step && _runs[run].Cleared <= time) ? -1 : run;
    }

    /// <summary>Gets the time of a run that is over: since its start, as seen at a click step.</summary>
    /// <param name="run">The index of the run.</param>
    /// <param name="step">The number of clicks.</param>
    /// <returns>The time.</returns>
    public double LengthOf(int run, int step)
    {
        return _runs[run].EndStep <= step ? _runs[run].Elapsed : _runs[run].PlannedEnd - _runs[run].Begin;
    }

    /// <summary>Gets when a run ends as seen at a click step, where a later click has not come yet.</summary>
    /// <param name="run">The index of the run.</param>
    /// <param name="step">The number of clicks.</param>
    /// <returns>The time, or infinity.</returns>
    public double EndOf(int run, int step)
    {
        return _runs[run].EndStep <= step ? _runs[run].End : _runs[run].PlannedEnd;
    }
}
