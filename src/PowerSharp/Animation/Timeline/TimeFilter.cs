// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Animation;

/// <summary>Where a running node is.</summary>
/// <param name="Time">The filtered time in the pass, in milliseconds.</param>
/// <param name="Progress">The filtered time as a part of the pass, 0 to 1.</param>
/// <param name="Iteration">The number of passes before this one.</param>
internal readonly record struct LocalTime(double Time, double Progress, int Iteration);

/// <summary>Turns the time since the start of a node into the time of a pass: speed, then repetition, then the way back, then acceleration (spec 20 section 6.5, FR-ANI-408), then the time filter.</summary>
internal static class TimeFilter
{
    /// <summary>Gets the time in the pass.</summary>
    /// <param name="node">The node.</param>
    /// <param name="simple">The duration of one pass in one direction.</param>
    /// <param name="elapsed">The time since the start, in the time of the container.</param>
    /// <param name="ended">Whether the node is over, so that a full number of passes means the end of the last one.</param>
    /// <returns>The time.</returns>
    public static LocalTime Map(TimeGraphNode node, double simple, double elapsed, bool ended)
    {
        if (simple <= 0)
        {
            return new LocalTime(0, 1, 0);
        }

        double time = elapsed * Math.Abs(node.Speed);
        bool isBackwards = node.Speed < 0;
        double pass = node.AutoReverse ? simple * 2 : simple;
        if (isBackwards && DurationResolver.Local(node, simple) is var total && double.IsFinite(total))
        {
            time = Math.Max(0, total - time);
        }

        if (double.IsInfinity(simple))
        {
            return new LocalTime(time, 0, 0);
        }

        double passes = Math.Floor(time / pass);
        double rest = time - (passes * pass);

        // The last moment of a pass belongs to it when nothing follows, and always when time runs backwards.
        if ((ended || isBackwards) && passes >= 1 && rest <= pass * 1e-9)
        {
            passes--;
            rest = pass;
        }

        if (isBackwards && double.IsInfinity(DurationResolver.Local(node, simple)))
        {
            rest = pass - rest;
        }

        double inPass = node.AutoReverse && rest > simple ? pass - rest : rest;
        double progress = Curve(Ease(Math.Clamp(inPass / simple, 0, 1), node.Accelerate, node.Decelerate), node.FilterPoints);
        return new LocalTime(progress * simple, progress, (int)Math.Min(passes, int.MaxValue));
    }

    /// <summary>
    /// Speeds a pass up at its start and slows it down at its end. The speed goes up and down along half a wave of the cosine, as measured in videos that PowerPoint exported, and not evenly as in SMIL; both reach the
    /// same speed between and the same place at the end of each part.
    /// </summary>
    /// <param name="progress">The part of the time that is over.</param>
    /// <param name="accelerate">The part of the pass in which it speeds up.</param>
    /// <param name="decelerate">The part of the pass in which it slows down.</param>
    /// <returns>The part of the way that is done.</returns>
    public static double Ease(double progress, double accelerate, double decelerate)
    {
        if ((accelerate <= 0 && decelerate <= 0) || progress is <= 0 or >= 1)
        {
            return progress;
        }

        double rate = 1 / (1 - (accelerate / 2) - (decelerate / 2));
        return progress < accelerate ? rate * Ramp(progress, accelerate)
            : progress <= 1 - decelerate ? rate * (progress - (accelerate / 2))
            : 1 - (rate * Ramp(1 - progress, decelerate));
    }

    // The way after a time when the speed goes from 0 to 1 within the length.
    private static double Ramp(double time, double length)
    {
        return Math.Max(0, (time / 2) - (length * DeterministicMath.Sin(Math.PI * time / length) / (2 * Math.PI)));
    }
    /// <summary>Reads a time filter: pairs of a time and a value from 0 to 1, as in <c>0,0; .5,1; 1,1</c>.</summary>
    /// <param name="text">The filter.</param>
    /// <param name="points">The points, or <see langword="null"/> when there is no text.</param>
    /// <returns>Whether the text is empty or a filter whose times do not go back.</returns>
    public static bool TryRead(string? text, out (double Time, double Value)[]? points)
    {
        points = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        string[] parts = text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var read = new (double Time, double Value)[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            int comma = parts[i].IndexOf(',', StringComparison.Ordinal);
            if (comma < 0
                || !double.TryParse(parts[i].AsSpan(0, comma), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double time)
                || !double.TryParse(parts[i].AsSpan(comma + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value)
                || !(time >= (i == 0 ? 0 : read[i - 1].Time) && time <= 1)
                || !(value is >= 0 and <= 1))
            {
                return false;
            }

            read[i] = (time, value);
        }

        points = read.Length == 0 ? null : read;
        return true;
    }

    private static double Curve(double progress, (double Time, double Value)[]? points)
    {
        if (points is null)
        {
            return progress;
        }

        if (progress <= points[0].Time)
        {
            return points[0].Value;
        }

        for (int i = 1; i < points.Length; i++)
        {
            (double time, double value) = points[i];
            if (progress <= time)
            {
                (double before, double from) = points[i - 1];
                return time == before ? value : from + ((value - from) * (progress - before) / (time - before));
            }
        }

        return points[^1].Value;
    }
}
