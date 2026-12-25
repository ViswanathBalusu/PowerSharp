// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The scale of a logarithmic value axis (spec 17 section 6.3.5).</summary>
internal static class LogAxisScaler
{
    // Whole exponents are recognized up to this difference: the quotient of two logarithms is not exact.
    private const double ExponentTolerance = 1e-9;

    /// <summary>Gets the range of the positive values, or <see langword="null"/> when there are none.</summary>
    /// <param name="values">The values. NaN is a blank.</param>
    /// <param name="dropped">The number of zero and negative values, which a logarithmic axis cannot show (PS1702).</param>
    internal static DataRange? PositiveRange(ReadOnlySpan<double> values, out int dropped)
    {
        DataRange? range = null;
        dropped = 0;
        foreach (double value in values)
        {
            if (value > 0)
            {
                range = DataRange.Include(range, value);
            }
            else if (!double.IsNaN(value))
            {
                dropped++;
            }
        }

        return range;
    }

    /// <summary>Scales an axis.</summary>
    /// <param name="data">The range of the positive values, or <see langword="null"/> when there are none.</param>
    /// <param name="options">What the chart fixes, with a <see cref="AxisScaleOptions.LogBase"/>. Bounds that are not positive or do not enclose a range count as automatic.</param>
    /// <param name="extent">The room of the axis.</param>
    /// <param name="parameters">The constants.</param>
    /// <param name="trace">Gets what led to the scale, or <see langword="null"/>.</param>
    internal static AxisScale Scale(DataRange? data, AxisScaleOptions options, AxisExtent extent, AxisScalingParameters parameters, AxisScaleTrace? trace = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(parameters);
        double logBase = Math.Clamp(options.LogBase is { } value && !double.IsNaN(value) ? value : 10, 2, 1000);
        double? fixedMinimum = options.HasInconsistentBounds ? null : Bound(options.Minimum);
        double? fixedMaximum = options.HasInconsistentBounds ? null : Bound(options.Maximum);
        DataRange plotted = data ?? new DataRange(1, logBase);

        // An automatic axis always contains 1, where the bars start.
        double minimum = fixedMinimum ?? Power(logBase, Math.Min(0, Math.Floor(Exponent(Math.Min(plotted.Minimum, fixedMaximum ?? double.MaxValue), logBase))));
        double maximum = fixedMaximum ?? Power(logBase, Math.Max(0, Math.Ceiling(Exponent(plotted.Maximum, logBase))));
        if (!(maximum > minimum))
        {
            if (fixedMaximum is null)
            {
                maximum = minimum * logBase;
            }
            else
            {
                minimum = maximum / logBase;
            }
        }

        // The major unit is the smallest power of the base that leaves room for the labels, and the minor unit equals it.
        double powers = Math.Ceiling(Exponent(maximum, logBase) - Exponent(minimum, logBase) - ExponentTolerance);
        int budget = LinearAxisScaler.IntervalBudget(extent, parameters);
        double major = Factor(options.MajorUnit) ?? Power(logBase, Math.Max(1, Math.Ceiling(powers / budget)));
        if (trace is not null)
        {
            (trace.Data, trace.Budget, trace.RawStep) = (data, budget, DeterministicMath.Pow(logBase, powers / budget));
            trace.LabelExtent = LinearAxisScaler.GetSpacing(extent, parameters, 1);
        }

        return new AxisScale(minimum, maximum, major, Factor(options.MinorUnit) ?? major, logBase)
        {
            IsReversed = options.IsReversed,
            DisplayUnitDivisor = options.DisplayUnitDivisor,
            MinimumIsAuto = fixedMinimum is null,
            MaximumIsAuto = fixedMaximum is null,
            MajorUnitIsAuto = Factor(options.MajorUnit) is null,
            MinorUnitIsAuto = Factor(options.MinorUnit) is null,
        };
    }

    /// <summary>Gets the major ticks: the minimum times every power of the major unit.</summary>
    internal static double[] MajorTicks(AxisScale scale)
    {
        ArgumentNullException.ThrowIfNull(scale);
        List<double> ticks = [];
        for (int i = 0; i < NiceNumbers.MaxTicks; i++)
        {
            double tick = NiceNumbers.Round15(scale.Minimum * DeterministicMath.Pow(scale.MajorUnit, i));
            if (!(tick <= scale.Maximum * (1 + ExponentTolerance)))
            {
                break;
            }

            ticks.Add(tick);
        }

        return [.. ticks];
    }

    /// <summary>Gets the minor ticks between the major ones.</summary>
    /// <remarks>
    /// An automatic minor unit, and one that equals the base, gives j × base^n for whole j when the base is a whole number up to 10, and none otherwise.
    /// Another minor unit divides every major interval into equal steps of that many times its start (spec 17 open question 3).
    /// </remarks>
    internal static double[] MinorTicks(AxisScale scale)
    {
        ArgumentNullException.ThrowIfNull(scale);
        double logBase = scale.LogBase ?? 10;
        bool isAutomatic = scale.MinorUnitIsAuto || scale.MinorUnit == logBase;
        if (isAutomatic && (logBase > 10 || logBase != Math.Floor(logBase)))
        {
            return [];
        }

        double factor = isAutomatic ? logBase : scale.MajorUnit;
        double step = isAutomatic ? 1 : scale.MinorUnit;
        List<double> ticks = [];
        for (int i = 0; i < NiceNumbers.MaxTicks && ticks.Count < NiceNumbers.MaxTicks; i++)
        {
            double start = scale.Minimum * DeterministicMath.Pow(factor, i);
            if (!(start < scale.Maximum))
            {
                break;
            }

            for (int j = 1; ticks.Count < NiceNumbers.MaxTicks; j++)
            {
                double multiple = isAutomatic ? j + 1 : j * step;
                double tick = NiceNumbers.Round15(start * multiple);
                if (!(multiple < factor * (1 - ExponentTolerance)) || !(tick < scale.Maximum))
                {
                    break;
                }

                if (multiple > 1)
                {
                    ticks.Add(tick);
                }
            }
        }

        return [.. ticks];
    }

    private static double Exponent(double value, double logBase)
    {
        double exponent = DeterministicMath.Log(value) / DeterministicMath.Log(logBase);
        double nearest = Math.Round(exponent);
        return Math.Abs(exponent - nearest) <= ExponentTolerance ? nearest : exponent;
    }

    private static double Power(double logBase, double exponent)
    {
        return NiceNumbers.Round15(DeterministicMath.Pow(logBase, exponent));
    }

    private static double? Bound(double? value)
    {
        return value is > 0 and <= DataRange.MaxMagnitude ? value : null;
    }

    private static double? Factor(double? value)
    {
        return value is > 1 and <= DataRange.MaxMagnitude ? value : null;
    }
}
