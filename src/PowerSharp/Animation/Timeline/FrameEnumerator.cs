// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Transitions;

namespace PowerSharp.Animation;

/// <content>The frames.</content>
public sealed partial class SlideTimeline
{
    /// <summary>
    /// Gets the frames of the slide at a frame rate (FR-ANI-580). The time of a frame comes from its number, so that a long show does not drift. The last frame shows the state at the end and says why the frames end.
    /// </summary>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="FrameEnumerationOptions.Default"/>.</param>
    /// <param name="cancellationToken">A token that is checked before each frame.</param>
    /// <returns>The frames, evaluated one by one while they are read. They stop at the limit <see cref="ResourceLimits.MaxAnimationFrames"/> of <see cref="Options"/>.</returns>
    /// <exception cref="ArgumentException">The options are not valid.</exception>
    /// <exception cref="InvalidOperationException">The presentation was changed; reading a frame later throws it too.</exception>
    /// <exception cref="ResourceLimitExceededException">The limit was set to fail and there are more frames than it allows.</exception>
    public IEnumerable<AnimationFrame> EnumerateFrames(FrameEnumerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        Check();
        FrameEnumerationOptions effective = options ?? FrameEnumerationOptions.Default;
        effective.Validate();
        FramePlan plan = PlanFrames(effective);
        CheckFrameLimit(Options, (long)Math.Ceiling(plan.Duration * effective.FramesPerSecond / 1000) + 1);
        return Frames(plan, effective, 0, 0, Options.Limits.MaxAnimationFrames, isLast: true, null, cancellationToken);
    }

    internal static void CheckFrameLimit(TimelineOptions options, long frames)
    {
        if (frames > options.Limits.MaxAnimationFrames && options.Limits.GetAction(LimitIds.MaxAnimationFrames) == LimitAction.Fail)
        {
            options.Diagnostics.CreateReporter().ThrowLimitExceeded(LimitIds.MaxAnimationFrames, options.Limits.MaxAnimationFrames, frames);
        }
    }

    internal static double TimeOf(long frame, FrameEnumerationOptions options)
    {
        return frame * 1000 / options.FramesPerSecond;
    }

    internal FramePlan PlanFrames(FrameEnumerationOptions options)
    {
        double cap = options.IndefiniteRepeatCap.TotalMilliseconds;
        double transition = options.IncludeTransition && Transition.Kind != TransitionKind.None ? Transition.Duration.TotalMilliseconds : 0;
        bool clicks = options.Advance == AdvancePolicy.ClickAfterDelay;
        int shown = clicks ? ClickCount : 0;
        var starts = new List<double>();
        var durations = new List<TimeSpan>();
        double time = 0;
        bool isCut = false;
        for (int step = 0; step <= shown; step++)
        {
            starts.Add(time);
            double length = TimelineTime.Snap(SettledAfter(_schedule.Steps[step], cap)) + (clicks ? TimelineTime.Snap(options.ClickDelay.TotalMilliseconds) : 0);
            durations.Add(TimelineTime.ToTimeSpan(length));
            isCut |= _schedule.Steps[step].EndlessBegin >= 0;
            time += length;
        }

        if (options.Advance == AdvancePolicy.UseSlideTimings && Transition.AdvanceAfter is { } after)
        {
            // An effect that runs is not cut off by the time of the slide.
            time = Math.Max(time, after.TotalMilliseconds);
        }

        FrameEndReason reason = options.Advance == AdvancePolicy.StopAtClicks && ClickCount > 0 ? FrameEndReason.WaitingForClick : FrameEndReason.Completed;
        double total = transition + time;
        int remaining = ClickCount - shown;
        if (total > options.MaxDuration.TotalMilliseconds)
        {
            total = options.MaxDuration.TotalMilliseconds;
            reason = FrameEndReason.MaxDuration;
            remaining = ClickCount - Math.Max(0, starts.FindLastIndex(start => start <= total - transition));
        }

        // The clicks of the frames come at other moments than those of the schedule of the slide, which matters for effects without an end.
        TimelineSchedule schedule = shown == 0 ? _schedule : ContainerScheduler.Play(_graph, new TimelineInput { StepDurations = durations.GetRange(0, shown) }, cap);
        return new FramePlan(schedule, starts, transition, total, new FrameEnd(reason, remaining, isCut));
    }

    internal IEnumerable<AnimationFrame> Frames(FramePlan plan, FrameEnumerationOptions options, long firstFrame, double slideStart, long maxFrames, bool isLast, AnimationFrame? previous, CancellationToken cancellationToken)
    {
        double end = slideStart + plan.Duration;
        int step = 0;
        for (long frame = firstFrame; ; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Check();
            double time = TimeOf(frame, options);
            if (time >= end && !(isLast && (frame == firstFrame || TimeOf(frame - 1, options) < end)))
            {
                yield break;
            }

            bool isOver = time >= end || (!isLast && TimeOf(frame + 1, options) >= end);
            bool isAtLimit = frame + 1 >= maxFrames;
            double local = Math.Min(time, end) - slideStart;
            double? progress = local < plan.Transition ? local / plan.Transition : null;
            double inShow = Math.Max(0, local - plan.Transition);
            while (step + 1 < plan.Starts.Count && plan.Starts[step + 1] <= inShow)
            {
                step++;
            }

            var position = new TimelinePosition(step, TimelineTime.ToTimeSpan(inShow - plan.Starts[step]));
            SlideAnimationState state = previous is not null && previous.Position == position && frame > firstFrame ? previous.State : EvaluateAt(plan.Schedule, position, null);
            bool isSame = previous is not null && frame > firstFrame && previous.TransitionProgress == progress && (ReferenceEquals(previous.State, state) || previous.State.LooksLike(state));
            previous = new AnimationFrame(frame, TimelineTime.ToTimeSpan(time), position, state, progress, isSame, isOver ? plan.End : isAtLimit ? plan.End with { Reason = FrameEndReason.FrameLimit, RemainingSteps = ClickCount - step } : null);
            yield return previous;
            if (isAtLimit)
            {
                yield break;
            }
        }
    }

    /// <summary>What the frames of a slide show. Times are milliseconds.</summary>
    /// <param name="Schedule">The schedule with the clicks of the frames.</param>
    /// <param name="Starts">When each step starts after the transition.</param>
    /// <param name="Transition">How long the transition takes.</param>
    /// <param name="Duration">How long everything takes.</param>
    /// <param name="End">What the last frame says.</param>
    internal sealed record FramePlan(TimelineSchedule Schedule, List<double> Starts, double Transition, double Duration, FrameEnd End);
}
