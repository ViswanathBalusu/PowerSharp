// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Transitions;

namespace PowerSharp.Animation;

/// <summary>
/// The animations of a slide, ready to be evaluated: what every animated shape looks like at any moment of the show, after each click and at each time (spec 20 section 6.5).
/// </summary>
/// <remarks>
/// <para>
/// Compile a slide once and evaluate as many moments as needed. There is no clock and nothing is drawn or played: the same moment always gives the same state, on every platform. A timeline does not change after it was compiled and is
/// safe to use from several threads at once. It belongs to the version of the presentation that it was compiled from; after any change of the presentation it throws <see cref="InvalidOperationException"/>, and the slide must be
/// compiled again.
/// </para>
/// <para>
/// The show is divided into click steps. Step 0 is what happens by itself when the slide comes in, and each click of the viewer starts the next step. When a step is evaluated, everything of the steps before has run to its end. An
/// effect without an end counts as settled 10 seconds after it started (<see cref="DefaultIndefiniteCap"/>).
/// </para>
/// </remarks>
public sealed partial class SlideTimeline
{
    private readonly Presentation _presentation;
    private readonly long _version;
    private readonly TimeGraph _graph;
    private readonly TimelineSchedule _schedule;
    private CachedSchedule? _cached;
    private Workspace? _workspace;

    private SlideTimeline(Presentation presentation, TimeGraph graph, TimelineSchedule schedule, TimelineOptions options, EffectiveTransition transition)
    {
        _presentation = presentation;
        _version = presentation.Version;
        _graph = graph;
        _schedule = schedule;
        Options = options;
        Transition = transition;
        ReducedMotion = graph.Substitutions is { } substitutions || options.ReducedMotion
            ? new ReducedMotionReport(graph.Substitutions is null ? [] : [.. graph.Substitutions], transition.Kind is not (TransitionKind.None or TransitionKind.Fade or TransitionKind.Cut or TransitionKind.Dissolve))
            : null;
    }

    /// <summary>Gets how long an effect without an end runs before the engine takes the step as settled: 10 seconds.</summary>
    public static TimeSpan DefaultIndefiniteCap { get; } = TimeSpan.FromSeconds(10);

    /// <summary>Gets the number of clicks that the animations of the slide wait for.</summary>
    public int ClickCount => _schedule.Steps.Length - 1;

    /// <summary>Gets the options that the slide was compiled with.</summary>
    public TimelineOptions Options { get; }

    /// <summary>Gets the transition with which the slide comes in.</summary>
    public EffectiveTransition Transition { get; }

    /// <summary>Gets what <see cref="TimelineOptions.ReducedMotion"/> changed, or <see langword="null"/> when it is off.</summary>
    public ReducedMotionReport? ReducedMotion { get; }

    /// <summary>Gets whether the slide has animations.</summary>
    public bool HasAnimations => _graph.Slots.Length > 0;

    /// <summary>Compiles the animations of a slide (FR-ANI-400). The timing of its layout and master is not part of it.</summary>
    /// <param name="slide">The slide, which is not changed.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="TimelineOptions.Default"/>.</param>
    /// <returns>The timeline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The slide is not part of a presentation, or the options are not valid.</exception>
    public static SlideTimeline Compile(Slide slide, TimelineOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (slide.Presentation is not { } presentation || slide.Index < 0)
        {
            throw new ArgumentException("The slide is not part of a presentation.", nameof(slide));
        }

        TimelineOptions effective = options ?? TimelineOptions.Default;
        effective.Validate();
        DiagnosticsReporter reporter = effective.Diagnostics.CreateReporter();
        var graph = TimeGraph.Compile(slide, effective.ReducedMotion, reporter);
        TimelineSchedule schedule = ContainerScheduler.Play(graph, null, DefaultIndefiniteCap.TotalMilliseconds);
        if (schedule.WasCut)
        {
            reporter.Report(DiagnosticDescriptors.BehaviorSkippedByEngine, deduplicationKey: "timelineSchedule");
        }

        reporter.ThrowIfAborted();
        return new SlideTimeline(presentation, graph, schedule, effective, slide.GetEffectiveTransition());
    }

    /// <summary>Gets how long a step takes until everything in it has settled.</summary>
    /// <param name="step">The step, from 0 to <see cref="ClickCount"/>.</param>
    /// <returns>The time, or <see cref="TimeValue.Indefinite"/> when an effect of the step has no end.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="step"/> is not a step.</exception>
    /// <exception cref="InvalidOperationException">The presentation was changed.</exception>
    public TimeValue GetStepDuration(int step)
    {
        Check(step);
        TimelineStep at = _schedule.Steps[step];
        return at.EndlessBegin >= 0 ? TimeValue.Indefinite : TimeValue.FromMilliseconds((uint)Math.Clamp(Math.Ceiling(at.Settled - at.Start), 0, TimeValue.MaxMilliseconds));
    }

    /// <summary>Gets how long the effects of a step that end take, whatever goes on until the next click.</summary>
    internal TimeSpan GetSettledTime(int step)
    {
        Check(step);
        TimelineStep at = _schedule.Steps[step];
        return TimelineTime.ToTimeSpan(Math.Max(at.Settled - at.Start, 0));
    }

    private static double SettledAfter(TimelineStep step, double cap)
    {
        return Math.Max(step.Settled, step.EndlessBegin < 0 ? 0 : step.EndlessBegin + cap) - step.Start;
    }

    private void Check()
    {
        if (_presentation.Version != _version)
        {
            throw new InvalidOperationException("The presentation was changed after the timeline was compiled. Compile the slide again.");
        }
    }

    private void Check(int step)
    {
        Check();
        ArgumentOutOfRangeException.ThrowIfNegative(step);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(step, ClickCount);
    }

    // A show with other clicks has a schedule of its own. The last one is kept, because callers ask for many moments of the same show.
    private TimelineSchedule ScheduleOf(TimelineInput? input, int step, TimeSpan offset)
    {
        if (input is null || (input.Triggers.Count == 0 && input.StepDurations.Count == 0))
        {
            return _schedule;
        }

        // After the click that ended the step, the state is that of a show in which the viewer did not click.
        int? last = step < input.StepDurations.Count && offset > input.StepDurations[step] ? step : null;
        CachedSchedule? cached = Volatile.Read(ref _cached);
        if (cached is null || !ReferenceEquals(cached.Input, input) || cached.LastStep != last)
        {
            cached = new CachedSchedule(input, last, ContainerScheduler.Play(_graph, input, DefaultIndefiniteCap.TotalMilliseconds, last));
            Volatile.Write(ref _cached, cached);
        }

        return cached.Schedule;
    }

    private sealed record CachedSchedule(TimelineInput Input, int? LastStep, TimelineSchedule Schedule);

    /// <summary>The lists that an evaluation works with, kept for the next one.</summary>
    private sealed class Workspace(int slots)
    {
        public List<Contribution> Contributions { get; } = [];

        public List<int> Running { get; } = [];

        public SlotValues[] Values { get; } = new SlotValues[slots];
    }
}
