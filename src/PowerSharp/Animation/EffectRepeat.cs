// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>What ends the repeats of an effect.</summary>
public enum EffectRepeatKind
{
    /// <summary>The effect plays once.</summary>
    None,

    /// <summary>The effect plays a number of times.</summary>
    Count,

    /// <summary>The effect repeats until the next click.</summary>
    UntilNextClick,

    /// <summary>The effect repeats until the slide ends.</summary>
    UntilEndOfSlide,

    /// <summary>The effect repeats for a time.</summary>
    Time,
}

/// <summary>How often an effect plays (SR-ANI-213).</summary>
public readonly record struct EffectRepeat
{
    private EffectRepeat(EffectRepeatKind kind, double times, TimeSpan time)
    {
        Kind = kind;
        Times = times;
        Time = time;
    }

    /// <summary>Gets a repeat until the next click.</summary>
    public static EffectRepeat UntilNextClick => new(EffectRepeatKind.UntilNextClick, 0, default);

    /// <summary>Gets a repeat until the end of the slide.</summary>
    public static EffectRepeat UntilEndOfSlide => new(EffectRepeatKind.UntilEndOfSlide, 0, default);

    /// <summary>Gets an effect that plays once.</summary>
    public static EffectRepeat None => default;

    /// <summary>Gets what ends the repeats.</summary>
    public EffectRepeatKind Kind { get; }

    /// <summary>Gets how often the effect plays, for <see cref="EffectRepeatKind.Count"/>.</summary>
    public double Times { get; }

    /// <summary>Gets how long the effect repeats, for <see cref="EffectRepeatKind.Time"/>.</summary>
    public TimeSpan Time { get; }

    /// <summary>Gets a number of plays.</summary>
    /// <param name="times">The number, which can have a fraction.</param>
    /// <returns>The repeat.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The number is not more than 0, or too great.</exception>
    public static EffectRepeat Count(double times)
    {
        return times > 0 && RepeatCount.FromCount(times).Count is { } count
            ? new EffectRepeat(EffectRepeatKind.Count, count, default)
            : throw new ArgumentOutOfRangeException(nameof(times), times, "An effect plays more than 0 times.");
    }

    /// <summary>Gets a repeat for a time.</summary>
    /// <param name="time">The time.</param>
    /// <returns>The repeat.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The time is not more than 0, or too long.</exception>
    public static EffectRepeat For(TimeSpan time)
    {
        return time > TimeSpan.Zero && TemplateExpander.TimeOf(time, nameof(time)).Milliseconds is { } milliseconds
            ? new EffectRepeat(EffectRepeatKind.Time, 0, TimeSpan.FromMilliseconds(milliseconds))
            : throw new ArgumentOutOfRangeException(nameof(time), time, "The time must be more than 0.");
    }
}
