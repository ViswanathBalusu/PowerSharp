// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The scale of a linear value axis (spec 17 sections 6.3.2 to 6.3.4). The rules are measured with PowerPoint.</summary>
internal static class LinearAxisScaler
{
    // A range below this share of its values has no 15-digit tick values of its own, so the data counts as constant.
    private const double ConstantTolerance = 1e-12;

    /// <summary>Scales an axis.</summary>
    /// <param name="data">The range of the plotted values, or <see langword="null"/> when there are none.</param>
    /// <param name="options">What the chart fixes. Bounds that do not enclose a range count as automatic (FR-CHR-037); the caller reports them.</param>
    /// <param name="extent">The room of the axis.</param>
    /// <param name="parameters">The constants.</param>
    /// <param name="kind">What the values are.</param>
    /// <param name="trace">Gets what led to the scale, or <see langword="null"/>.</param>
    internal static AxisScale Scale(DataRange? data, AxisScaleOptions options, AxisExtent extent, AxisScalingParameters parameters, AxisRangeKind kind = AxisRangeKind.Values, AxisScaleTrace? trace = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(parameters);
        double? fixedMinimum = options.HasInconsistentBounds ? null : Bound(options.Minimum);
        double? fixedMaximum = options.HasInconsistentBounds ? null : Bound(options.Maximum);
        double? fixedMajor = Unit(options.MajorUnit);
        double? fixedMinor = Unit(options.MinorUnit);
        DataRange target = Target(data, fixedMinimum, fixedMaximum, kind, parameters, trace);
        int digits = 1;

        double major = fixedMajor ?? AutomaticMajor(target, fixedMinor, IntervalBudget(extent, parameters), parameters);
        DataRange bounds = RoundBounds(target, major, fixedMinimum, fixedMaximum);
        double minor = fixedMinor ?? NiceNumbers.Round15(major / parameters.MinorDivisions);
        if (extent.IsHorizontal && fixedMajor is null)
        {
            // Long numbers need more room.
            digits = IntegerDigits(target);
            int budget = IntervalBudget(extent, parameters, digits);
            major = AutomaticMajor(target, fixedMinor, budget, parameters);
            bounds = RoundBounds(target, major, fixedMinimum, fixedMaximum);
            minor = fixedMinor ?? NiceNumbers.Round15(major / parameters.MinorDivisions);
            major = WithoutCollisions(bounds, major, extent, parameters);
        }

        if (trace is not null)
        {
            trace.Budget = IntervalBudget(extent, parameters, digits);
            trace.LabelExtent = GetSpacing(extent, parameters, digits);
            trace.RawStep = GetRawStep(target, (int)trace.Budget, parameters);
        }

        return new AxisScale(bounds.Minimum, bounds.Maximum, major, minor)
        {
            IsReversed = options.IsReversed,
            DisplayUnitDivisor = options.DisplayUnitDivisor,
            MinimumIsAuto = fixedMinimum is null,
            MaximumIsAuto = fixedMaximum is null,
            MajorUnitIsAuto = fixedMajor is null,
            MinorUnitIsAuto = fixedMinor is null,
        };
    }

    /// <summary>Gets the most major intervals that an axis has room for, at least 1 (section 6.3.3 step 1).</summary>
    /// <param name="extent">The room of the axis.</param>
    /// <param name="parameters">The constants.</param>
    /// <param name="integerDigits">The number of digits before the decimal separator of the largest value of a horizontal axis.</param>
    internal static int IntervalBudget(AxisExtent extent, AxisScalingParameters parameters, int integerDigits = 1)
    {
        double intervals = extent.IsHorizontal
            ? extent.Length / GetSpacing(extent, parameters, integerDigits)
            : (extent.Length / extent.LabelExtent) - parameters.ReservedLabelHeights;
        intervals = Math.Floor(intervals + 1e-9);
        return intervals >= 1 ? (int)Math.Min(intervals, NiceNumbers.MaxTicks) : 1;
    }

    /// <summary>Gets the room that a label needs along an axis.</summary>
    internal static double GetSpacing(AxisExtent extent, AxisScalingParameters parameters, int integerDigits)
    {
        return extent.IsHorizontal
            ? extent.FontSize * Math.Max(parameters.MinHorizontalSpacingEm, (parameters.HorizontalSpacingPerDigitEm * integerDigits) + parameters.HorizontalSpacingOffsetEm)
            : extent.LabelExtent;
    }

    /// <summary>Gets the bounds before they are rounded to the major unit (section 6.3.2, with the fixed bounds in place of the data).</summary>
    internal static DataRange Target(DataRange? data, double? fixedMinimum, double? fixedMaximum, AxisRangeKind kind, AxisScalingParameters parameters, AxisScaleTrace? trace = null)
    {
        // Without values the axis is that of the value 1.
        DataRange plotted = data ?? new DataRange(1, 1);
        double low = fixedMinimum ?? plotted.Minimum;
        double high = fixedMaximum ?? plotted.Maximum;
        if (fixedMinimum is not null && high <= low)
        {
            // All data lies beyond the fixed bound. The axis then goes to twice that bound.
            Tell(AxisScaleRule.BeyondFixedBound);
            return new DataRange(low, low > 0 ? 2 * low : low < 0 ? 0 : 1);
        }

        if (fixedMaximum is not null && low >= high)
        {
            Tell(AxisScaleRule.BeyondFixedBound);
            return new DataRange(high < 0 ? 2 * high : high > 0 ? 0 : -1, high);
        }

        double range = high - low;
        bool isConstant = range <= ConstantTolerance * Math.Max(Math.Abs(low), Math.Abs(high));
        if (isConstant)
        {
            // Constant data: from zero to beyond the value, and 0 to 1 for zero.
            if (high == 0)
            {
                Tell(AxisScaleRule.Constant);
                return new DataRange(fixedMinimum ?? 0, fixedMaximum ?? 1);
            }

            low = Math.Min(low, 0);
            high = Math.Max(high, 0);
            range = high - low;
        }

        double extension = range * (kind == AxisRangeKind.Coordinates ? parameters.CoordinateRangeExtension : parameters.NarrowRangeExtension);
        double threshold = parameters.ZeroBaselineRatio * Math.Max(Math.Abs(low), Math.Abs(high));
        bool reachesZero = range > threshold * (1 + ConstantTolerance);
        Tell(isConstant ? AxisScaleRule.Constant
            : low >= 0 ? reachesZero ? AxisScaleRule.FromZeroUp : AxisScaleRule.AboveZero
            : high <= 0 ? reachesZero ? AxisScaleRule.FromZeroDown : AxisScaleRule.BelowZero
            : AxisScaleRule.AroundZero);
        _ = trace?.Threshold = isConstant ? double.NaN : threshold;
        double bottom = low < 0 ? low : reachesZero ? 0 : low - extension;
        double top = high > 0 ? high : reachesZero ? 0 : high + extension;

        // The headroom is a share of the distance to the other end of the axis; coordinates away from zero measure it on the data.
        bool ofData = kind == AxisRangeKind.Coordinates && !reachesZero;
        double headroom = kind is AxisRangeKind.Radius or AxisRangeKind.Shares ? 0 : parameters.HeadroomFraction;
        double maximum = high > 0 ? high + (headroom * (high - (fixedMinimum ?? (ofData ? low : bottom)))) : top;
        double minimum = low < 0 ? low - (headroom * ((fixedMaximum ?? (ofData ? high : top)) - low)) : bottom;
        if (parameters.BubbleHeadroom > 0)
        {
            // A bubble has the same room on both sides, and zero stays on the axis unless the room of a bubble goes beyond it.
            (double start, double end) = reachesZero ? (Math.Min(low, 0), Math.Max(high, 0)) : (low, high);
            double room = (headroom + parameters.BubbleHeadroom) * (end - start);
            minimum = Math.Min(start, (fixedMinimum ?? plotted.Minimum) - room);
            maximum = Math.Max(end, (fixedMaximum ?? plotted.Maximum) + room);
        }

        return new DataRange(fixedMinimum ?? minimum, fixedMaximum ?? maximum);

        void Tell(AxisScaleRule rule)
        {
            if (trace is not null)
            {
                (trace.Rule, trace.Data) = (rule, data);
            }
        }
    }

    private static double AutomaticMajor(DataRange target, double? fixedMinor, int budget, AxisScalingParameters parameters)
    {
        return Math.Max(NiceNumbers.StepAtLeast(GetRawStep(target, budget, parameters), [.. parameters.NiceMantissas]), fixedMinor ?? 0);
    }

    private static double GetRawStep(DataRange target, int budget, AxisScalingParameters parameters)
    {
        int intervals = Math.Min(budget, parameters.MaxIntervals);
        return Math.Max((target.Maximum / intervals) - (target.Minimum / intervals), double.Epsilon);
    }

    // An automatic bound is a whole number of units from the fixed one, and a multiple of the unit when both are automatic.
    private static DataRange RoundBounds(DataRange target, double major, double? fixedMinimum, double? fixedMaximum)
    {
        double minimum = fixedMinimum
            ?? (fixedMaximum is { } top ? NiceNumbers.Round15(top - NiceNumbers.Ceiling(top - target.Minimum, major)) : NiceNumbers.Floor(target.Minimum, major));
        double maximum = fixedMaximum
            ?? (fixedMinimum is { } bottom ? NiceNumbers.Round15(bottom + NiceNumbers.Ceiling(target.Maximum - bottom, major)) : NiceNumbers.Ceiling(target.Maximum, major));
        return new DataRange(minimum, maximum);
    }

    private static int IntegerDigits(DataRange target)
    {
        double size = Math.Max(Math.Abs(target.Minimum), Math.Abs(target.Maximum));
        return size < 10 ? 1 : (int)Math.Floor(DeterministicMath.Log10(size) + 1e-12) + 1;
    }

    private static double WithoutCollisions(DataRange bounds, double major, AxisExtent extent, AxisScalingParameters parameters)
    {
        if (extent.LabelWidth is not { } measure)
        {
            return major;
        }

        double widest = 0;
        foreach (double tick in NiceNumbers.Ticks(bounds.Minimum, bounds.Maximum, major))
        {
            // Beyond two decimal places the label counts as if it had two.
            widest = Math.Max(widest, Math.Min(measure(tick), measure(Math.Truncate(tick)) + (parameters.MaxFractionWidthEm * extent.FontSize)));
        }

        double room = extent.Length - (parameters.HorizontalMarginEm * extent.FontSize) - (widest / 2);
        double share = major / (bounds.Maximum - bounds.Minimum);

        // Beyond one interval there is only the label of the minimum left.
        while (share <= 1 && room * share < widest)
        {
            major *= 2;
            share *= 2;
        }

        return major;
    }

    private static double? Bound(double? value)
    {
        return value is { } bound && !double.IsNaN(bound) ? Math.Clamp(bound, -DataRange.MaxMagnitude, DataRange.MaxMagnitude) : null;
    }

    private static double? Unit(double? value)
    {
        return value is > 0 and <= DataRange.MaxMagnitude ? value : null;
    }
}
