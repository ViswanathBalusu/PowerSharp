// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes.Geometry;

#pragma warning disable PSR003 // The search compares positions in fractional shape-local EMU, as evaluated geometry holds them.

/// <content>Handle inversion (spec 09 section 6.8, FR-SHP-138).</content>
public sealed partial record PresetGeometry
{
    private const int BisectionSteps = 40;

    private const int MaxPasses = 8;

    private const int Samples = 64;

    // The range searched for a value whose handle declares no limit.
    private const double UnlimitedValue = 1_000_000;

    private const double FullCircle = 21_600_000;

    /// <summary>
    /// Returns the geometry whose adjust values put a handle nearest to a point, so that a handle can be dragged numerically. Each of the two values of
    /// the handle is solved on its own within the limits of the handle: by bisection when the positions at the limits bracket the point, and otherwise by
    /// sampling 64 values and bisecting around the best one.
    /// </summary>
    /// <param name="handleIndex">The position of the handle in <see cref="EvaluatedGeometry.Handles"/>.</param>
    /// <param name="localPoint">The point in the coordinates of the shape, from its top-left corner.</param>
    /// <param name="size">The size of the shape.</param>
    /// <returns>The new geometry; this one when the handle moves no value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="handleIndex"/> is not a handle of the preset.</exception>
    public PresetGeometry WithHandlePosition(int handleIndex, Point2D localPoint, Size2D size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(handleIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(handleIndex, GeometryEvaluator.Evaluate(this, size.Width, size.Height).Handles.Count, nameof(handleIndex));
        double targetX = localPoint.X.Emu;
        double targetY = localPoint.Y.Emu;
        double centerX = size.Width.Emu / 2.0;
        double centerY = size.Height.Emu / 2.0;

        // The first value of a polar handle is its radius and the second its angle; those of an XY handle are x and y. The angle goes first, while the
        // radius is still the declared one: at the end of its range an ellipse can be flat, and then no angle moves the handle. One value can move the
        // position of the other, so the two are solved again until they stay.
        PresetGeometry result = this;
        for (int pass = 0; pass < MaxPasses; pass++)
        {
            PresetGeometry before = result;
            result = result.Solve(handleIndex, size, first: false, Error);
            result = result.Solve(handleIndex, size, first: true, Error);
            if (result.Equals(before))
            {
                break;
            }
        }

        return result;

        double Error(EvaluatedHandle handle, bool first)
        {
            if (handle.Kind == HandleKind.XY)
            {
                return first ? handle.X - targetX : handle.Y - targetY;
            }

            if (first)
            {
                return Distance(handle.X - centerX, handle.Y - centerY) - Distance(targetX - centerX, targetY - centerY);
            }

            double difference = DeterministicMath.Atan2(handle.Y - centerY, handle.X - centerX) - DeterministicMath.Atan2(targetY - centerY, targetX - centerX);
            return Math.IEEERemainder(difference, 2 * Math.PI) * (FullCircle / (2 * Math.PI));
        }
    }

    private static double Distance(double x, double y)
    {
        return Math.Sqrt((x * x) + (y * y));
    }

    private PresetGeometry Solve(int handleIndex, Size2D size, bool first, Func<EvaluatedHandle, bool, double> error)
    {
        EvaluatedHandle handle = GeometryEvaluator.Evaluate(this, size.Width, size.Height).Handles[handleIndex];
        EvaluatedHandleBinding binding = first ? handle.First : handle.Second;
        if (binding.Guide is not { } name)
        {
            return this;
        }

        bool angle = handle.Kind == HandleKind.Polar && !first;
        double minimum = binding.Minimum ?? (angle ? 0 : -UnlimitedValue);
        double maximum = binding.Maximum ?? (angle ? FullCircle - 1 : UnlimitedValue);
        long low = (long)Math.Ceiling(Math.Min(minimum, maximum));
        long high = Math.Max(low, (long)Math.Floor(Math.Max(minimum, maximum)));

        long best = low;
        double bestError = double.PositiveInfinity;
        double atLow = Try(low);
        double atHigh = Try(high);
        if (Brackets(atLow, atHigh))
        {
            Bisect(low, atLow, high);
        }
        else
        {
            long previous = low;
            double previousError = atLow;
            for (int i = 1; i < Samples; i++)
            {
                long value = low + (long)Math.Round((double)(high - low) * i / (Samples - 1), MidpointRounding.ToEven);
                double current = Try(value);
                if (Brackets(previousError, current))
                {
                    Bisect(previous, previousError, value);
                }

                (previous, previousError) = (value, current);
            }

            // A position that turns back between the samples: close in on the best one.
            for (long step = (high - low) / (Samples - 1); step > 0; step /= 2)
            {
                long at = best;
                _ = Try(Math.Max(low, at - step));
                _ = Try(Math.Min(high, at + step));
            }
        }

        // The declared value stays when no other value is closer.
        double current0 = Math.Abs(error(handle, first));
        return current0 <= bestError ? this : WithAdjustment(name, best);

        double Try(long value)
        {
            double at = error(GeometryEvaluator.Evaluate(WithAdjustment(name, value), size.Width, size.Height).Handles[handleIndex], first);
            if (Math.Abs(at) < bestError)
            {
                (best, bestError) = (value, Math.Abs(at));
            }

            return at;
        }

        // Angles wrap: a change of sign across half a turn is the wrap, not a root.
        bool Brackets(double a, double b)
        {
            return ((a <= 0 && b >= 0) || (a >= 0 && b <= 0)) && (!angle || Math.Abs(a - b) < FullCircle / 2);
        }

        void Bisect(long from, double atFrom, long to)
        {
            for (int i = 0; i < BisectionSteps && to - from > 1 && bestError > 0; i++)
            {
                long middle = from + ((to - from) / 2);
                double at = Try(middle);
                if (Brackets(atFrom, at))
                {
                    to = middle;
                }
                else
                {
                    (from, atFrom) = (middle, at);
                }
            }
        }
    }
}
