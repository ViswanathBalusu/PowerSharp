// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>How the frames of a slide go on from one click step to the next (FR-ANI-582).</summary>
public enum AdvancePolicy
{
    /// <summary>
    /// Nobody clicks: the frames show what happens by itself and end when that is over and the time of the transition after which the slide goes on has passed.
    /// </summary>
    UseSlideTimings,

    /// <summary>Somebody clicks <see cref="FrameEnumerationOptions.ClickDelay"/> after each step has settled.</summary>
    ClickAfterDelay,

    /// <summary>The frames end where the slide waits for the first click.</summary>
    StopAtClicks,
}

/// <summary>Which frames <see cref="SlideTimeline.EnumerateFrames"/> gives (spec 20 section 3.9). The record is immutable and safe to share between threads.</summary>
public sealed record FrameEnumerationOptions : OptionsBase
{
    /// <summary>The most frames per second.</summary>
    public const double MaxFramesPerSecond = 120;

    /// <summary>Gets the options that are used when none are given.</summary>
    public static FrameEnumerationOptions Default { get; } = new();

    /// <summary>Gets the number of frames per second, above 0 and at most <see cref="MaxFramesPerSecond"/>.</summary>
    public double FramesPerSecond { get; init; } = 30;

    /// <summary>Gets how the frames go on from one click step to the next.</summary>
    public AdvancePolicy Advance { get; init; }

    /// <summary>Gets the time between the end of a step and the click, for <see cref="AdvancePolicy.ClickAfterDelay"/>.</summary>
    public TimeSpan ClickDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets whether the first frames cover the transition with which the slide comes in.</summary>
    public bool IncludeTransition { get; init; } = true;

    /// <summary>Gets the most time that the frames of one slide cover.</summary>
    public TimeSpan MaxDuration { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Gets how long an effect without an end runs before its step counts as settled.</summary>
    public TimeSpan IndefiniteRepeatCap { get; init; } = SlideTimeline.DefaultIndefiniteCap;

    /// <inheritdoc/>
    public override void Validate()
    {
        if (!(FramesPerSecond is > 0 and <= MaxFramesPerSecond))
        {
            ThrowInvalid(nameof(FramesPerSecond), FormattableString.Invariant($"FramesPerSecond must be above 0 and at most {MaxFramesPerSecond}, but is {FramesPerSecond}."));
        }

        if (!Enum.IsDefined(Advance))
        {
            ThrowInvalid(nameof(Advance), FormattableString.Invariant($"Advance must be UseSlideTimings, ClickAfterDelay or StopAtClicks, but is {(int)Advance}."));
        }

        RequirePositive(ClickDelay, nameof(ClickDelay));
        RequirePositive(MaxDuration, nameof(MaxDuration));
        RequirePositive(IndefiniteRepeatCap, nameof(IndefiniteRepeatCap));
    }

    private static void RequirePositive(TimeSpan value, string name)
    {
        if (value <= TimeSpan.Zero)
        {
            ThrowInvalid(name, FormattableString.Invariant($"{name} must be above 0, but is {value}."));
        }
    }
}

/// <summary>Why the frames of a slide end.</summary>
public enum FrameEndReason
{
    /// <summary>Everything was shown that the options ask for.</summary>
    Completed,

    /// <summary>The slide waits for a click.</summary>
    WaitingForClick,

    /// <summary><see cref="FrameEnumerationOptions.MaxDuration"/> was reached.</summary>
    MaxDuration,

    /// <summary>The limit <c>MaxAnimationFrames</c> was reached.</summary>
    FrameLimit,
}

/// <summary>What the last frame of a slide says about the end. The record is immutable.</summary>
/// <param name="Reason">Why the frames end.</param>
/// <param name="RemainingSteps">The number of clicks that were not shown.</param>
/// <param name="HasCutIndefinite">Whether an effect without an end was cut off.</param>
public sealed record FrameEnd(FrameEndReason Reason, int RemainingSteps, bool HasCutIndefinite);

/// <summary>A frame of a slide (spec 20 section 3.9). The record is immutable.</summary>
/// <param name="Index">The number of the frame, from 0.</param>
/// <param name="Time">The time of the frame: its number divided by the frames per second.</param>
/// <param name="Position">The moment of the show; during the transition it is the start of step 0.</param>
/// <param name="State">What the animated shapes look like.</param>
/// <param name="TransitionProgress">How far the transition is, from 0 to below 1, or <see langword="null"/> after it.</param>
/// <param name="SameAsPrevious">Whether the frame gives the same picture as the one before, so that an encoder can join them.</param>
/// <param name="End">Why the frames end, on the last frame of a slide; otherwise <see langword="null"/>.</param>
public sealed record AnimationFrame(long Index, TimeSpan Time, TimelinePosition Position, SlideAnimationState State, double? TransitionProgress, bool SameAsPrevious, FrameEnd? End = null);
