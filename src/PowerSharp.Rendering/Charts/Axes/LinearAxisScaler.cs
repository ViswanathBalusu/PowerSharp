// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The scale of a linear value axis (spec 17 sections 6.3.2 to 6.3.4).</summary>
internal static class LinearAxisScaler
{
    // A range below this share of its values has no 15-digit tick values of its own, so the data counts as constant.
    private const double ConstantTolerance = 1e-12;

    /// <summary>Scales an axis.</summary>
    /// <param name="data">The range of the plotted values, or <see langword="null"/> when there are none.</param>
    /// <param name="options">What the chart fixes. Bounds that do not enclose a range count as automatic (FR-CHR-037); the caller reports them.</param>
    /// <param name="extent">The room of the axis.</param>
    /// <param name="parameters">The constants.</param>
    internal static AxisScale Scale(DataRange? data, AxisScaleOptions options, AxisExtent extent, AxisScalingParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(parameters);
        double? fixedMinimum = options.HasInconsistentBounds ? null : Bound(options.Minimum);
        double? fixedMaximum = options.HasInconsistentBounds ? null : Bound(options.Maximum);
        double? fixedMajor = Unit(options.MajorUnit);
        int budget = IntervalBudget(extent, parameters);
        DataRange target = Target(data, fixedMinimum, fixedMaximum, parameters);
        double[] mantissas = [.. parameters.NiceMantissas];

        double major = fixedMajor ?? NiceNumbers.StepAtLeast(RawStep(target, budget), mantissas);
        DataRange bounds = RoundBounds(target, major, fixedMinimum, fixedMaximum);
        for (int i = 0; fixedMajor is null && i < parameters.MaxRoundingIterations && Intervals(bounds, major) > budget; i++)
        {
            major = NiceNumbers.NextStep(major, mantissas);
            bounds = RoundBounds(target, major, fixedMinimum, fixedMaximum);
        }

        return new AxisScale(bounds.Minimum, bounds.Maximum, major, Unit(options.MinorUnit) ?? NiceNumbers.Round15(major / parameters.MinorDivisions))
        {
            IsReversed = options.IsReversed,
            DisplayUnitDivisor = options.DisplayUnitDivisor,
            MinimumIsAuto = fixedMinimum is null,
            MaximumIsAuto = fixedMaximum is null,
            MajorUnitIsAuto = fixedMajor is null,
            MinorUnitIsAuto = Unit(options.MinorUnit) is null,
        };
    }

    /// <summary>Scales the axis of a group that is stacked to 100 percent: 0 to 1, or from −1 when a value is negative (FR-CHR-039).</summary>
    /// <param name="data">The range of the shares, or <see langword="null"/> when there are none.</param>
    /// <param name="options">What the chart fixes.</param>
    /// <param name="extent">The room of the axis.</param>
    /// <param name="parameters">The constants.</param>
    internal static AxisScale ScalePercent(DataRange? data, AxisScaleOptions options, AxisExtent extent, AxisScalingParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(options);
        AxisScaleOptions usable = options.HasInconsistentBounds ? options with { Minimum = null, Maximum = null } : options;
        double minimum = usable.Minimum ?? (data is { Minimum: < 0 } ? -1 : 0);
        double maximum = usable.Maximum ?? 1;
        AxisScale scale = minimum < maximum
            ? Scale(data, usable with { Minimum = minimum, Maximum = maximum }, extent, parameters)
            : Scale(data, usable, extent, parameters);
        return scale with { MinimumIsAuto = usable.Minimum is null, MaximumIsAuto = usable.Maximum is null };
    }

    /// <summary>Gets the most major intervals that an axis has room for, at least 1 (section 6.3.3 step 1).</summary>
    internal static int IntervalBudget(AxisExtent extent, AxisScalingParameters parameters)
    {
        double spacing = extent.IsHorizontal
            ? extent.LabelExtent + (parameters.MinMajorSpacingExtraEm * extent.FontSize)
            : extent.LabelExtent * parameters.MinMajorSpacingLineHeights;
        double intervals = Math.Floor(extent.Length / spacing);
        return intervals >= 1 ? (int)Math.Min(intervals, NiceNumbers.MaxTicks) : 1;
    }

    /// <summary>Gets the bounds before they are rounded to the major unit (section 6.3.2, with the fixed bounds in place of the data).</summary>
    internal static DataRange Target(DataRange? data, double? fixedMinimum, double? fixedMaximum, AxisScalingParameters parameters)
    {
        DataRange plotted = data ?? new DataRange(0, 0);
        double low = fixedMinimum ?? plotted.Minimum;
        double high = fixedMaximum ?? plotted.Maximum;
        if (high < low)
        {
            // All data lies beyond the fixed bound, which then stands for the data as well.
            low = fixedMinimum ?? high;
            high = fixedMaximum ?? low;
        }

        return new DataRange(fixedMinimum ?? -AutomaticMaximum(-high, -low, isMirrored: true, parameters), fixedMaximum ?? AutomaticMaximum(low, high, isMirrored: false, parameters));
    }

    private static double AutomaticMaximum(double low, double high, bool isMirrored, AxisScalingParameters parameters)
    {
        double range = high - low;
        if (range <= ConstantTolerance * Math.Max(Math.Abs(low), Math.Abs(high)))
        {
            // Constant data: from zero to beyond the value, and 0 to 1 for zero.
            return high switch
            {
                > 0 => high * (1 + parameters.HeadroomFraction),
                < 0 => 0,
                _ => isMirrored ? 0 : 1,
            };
        }

        return high > 0 ? high + (parameters.HeadroomFraction * range)
            : range > parameters.ZeroBaselineRatio * -low ? 0
            : high + (parameters.NarrowRangeExtension * range);
    }

    private static double RawStep(DataRange target, int budget)
    {
        double step = (target.Maximum / budget) - (target.Minimum / budget);

        // The fixed bound can equal the automatic one. The step then follows the size of the bound.
        return step > 0 ? step : Math.Max(Math.Abs(target.Maximum), 1) / budget;
    }

    private static DataRange RoundBounds(DataRange target, double major, double? fixedMinimum, double? fixedMaximum)
    {
        double minimum = fixedMinimum ?? NiceNumbers.Floor(target.Minimum, major);
        double maximum = fixedMaximum ?? NiceNumbers.Ceiling(target.Maximum, major);
        return minimum < maximum ? new DataRange(minimum, maximum)
            : fixedMaximum is null ? new DataRange(minimum, minimum + major)
            : new DataRange(maximum - major, maximum);
    }

    private static double Intervals(DataRange bounds, double major)
    {
        return Math.Round((bounds.Maximum / major) - (bounds.Minimum / major), 6);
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
