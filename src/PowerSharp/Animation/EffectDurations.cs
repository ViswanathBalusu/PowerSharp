// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>How long effects take, and how that changes (FR-ANI-262, FR-ANI-270).</summary>
internal static class EffectDurations
{
    // A behavior of 1 ms sets a value at once: PowerPoint keeps it so when it changes the duration of the effect.
    private const long Instant = 1;

    /// <summary>Gets when the last behavior of an effect ends, counted from the start of the effect, without the repeats and the speed of the effect itself.</summary>
    /// <param name="effect">The effect.</param>
    /// <returns>The time in milliseconds, or <see langword="null"/> when it has no end.</returns>
    public static long? Of(TimeNode effect)
    {
        if (effect.Timing.Duration is { } own)
        {
            return own.Milliseconds;
        }

        long end = 0;
        if (effect.ChildrenOrNull is { } children)
        {
            foreach (TimeNode child in children)
            {
                if (EffectNodes.ActiveDurationOf(child) is not { } duration)
                {
                    return null;
                }

                end = Math.Max(end, EffectNodes.DelayOf(child) + duration);
            }
        }

        return Math.Min(end, TimeValue.MaxMilliseconds);
    }

    /// <summary>Gets when the groups after an effect start, as PowerPoint counts it: with its words or letters, its repeats and its way back, but without its speed and a repeat for a time, and 0 for one that sets a value at once or has no end.</summary>
    /// <param name="effect">The effect.</param>
    /// <returns>The time in milliseconds from the start of the group of the effect.</returns>
    public static long EndForGroups(TimeNode effect)
    {
        CommonTimeNode timing = effect.Timing;
        long delay = EffectNodes.DelayOf(effect);
        if (Of(effect) is not { } duration || duration <= Instant || timing.RepeatCount?.IsIndefinite == true)
        {
            return delay;
        }

        long units = timing.Iterate is { } iterate ? TextUnits.Count(effect, iterate.Unit) : 0;
        double pass = units > 1 ? duration + ((units - 1) * (timing.Iterate!.IntervalTime?.Milliseconds ?? (duration * timing.Iterate.IntervalFraction!.Value.Units / (double)Primitives.Ratio.UnitsPerWhole))) : duration;
        double total = pass * (timing.AutoReverse == true ? 2d : 1d) * (timing.RepeatCount?.Count ?? 1);
        return delay + (long)Math.Min(Math.Round(total, MidpointRounding.ToEven), TimeValue.MaxMilliseconds);
    }

    /// <summary>Changes the duration of an effect, and that of each behavior in proportion.</summary>
    /// <param name="effect">The effect.</param>
    /// <param name="duration">The new duration in milliseconds, or <see langword="null"/> for no end.</param>
    public static void Set(TimeNode effect, long? duration)
    {
        long? old = Of(effect);
        if (old == duration)
        {
            return;
        }

        if (effect.Timing.Duration is not null)
        {
            effect.Timing.Duration = ToTime(duration);
        }

        foreach (TimeNode child in effect.ChildrenOrNull ?? System.Linq.Enumerable.Empty<TimeNode>())
        {
            if (child is BehaviorNode && child.Timing.Duration?.Milliseconds is { } instant and <= (uint)Instant)
            {
                // What happens at the end of the effect goes on doing so.
                long delay = EffectNodes.DelayOf(child);
                if (duration is { } length && old is > 0 && (delay > 0 || old <= Instant))
                {
                    EffectNodes.SetDelay(child, delay + instant == old ? length - instant : Scaled(delay, length, old.Value));
                }

                continue;
            }

            foreach (TimeNode node in EffectNodes.NodesOf(child))
            {
                Scale(node, old, duration);
            }
        }
    }

    private static void Scale(TimeNode node, long? old, long? duration)
    {
        if (duration is not { } length || old is not > 0)
        {
            // There is no proportion to an effect without an end.
            if (node is BehaviorNode || node.Timing.Duration is not null)
            {
                node.Timing.Duration = ToTime(duration);
            }

            return;
        }

        if (node.Timing.Duration?.Milliseconds is { } own)
        {
            node.Timing.Duration = ToTime(Scaled(own, length, old.Value));
        }

        if (EffectNodes.DelayOf(node) is > 0 and { } delay)
        {
            EffectNodes.SetDelay(node, Scaled(delay, length, old.Value));
        }
    }

    private static long Scaled(long value, long length, long old)
    {
        return (long)Math.Round(value * (decimal)length / old, MidpointRounding.ToEven);
    }

    private static TimeValue ToTime(long? milliseconds)
    {
        return milliseconds is { } value ? TimeValue.FromMilliseconds((uint)Math.Clamp(value, 0, TimeValue.MaxMilliseconds)) : TimeValue.Indefinite;
    }
}
