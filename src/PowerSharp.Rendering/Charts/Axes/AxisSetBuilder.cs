// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>How the series of a chart group add up.</summary>
internal enum AxisStacking
{
    /// <summary>Not at all: every value counts by itself.</summary>
    None = 0,

    /// <summary>By their values.</summary>
    Stacked = 1,

    /// <summary>By their share of the category.</summary>
    Percent = 2,
}

/// <summary>The kind of the X axis of a pair of axes.</summary>
internal enum CategoryScaleKind
{
    /// <summary>Categories in equal slots.</summary>
    Text = 0,

    /// <summary>Dates.</summary>
    Date = 1,

    /// <summary>Numbers: the X values of scatter and bubble charts.</summary>
    Value = 2,
}

/// <summary>The plotted numbers of one series.</summary>
/// <param name="Values">The values by point. NaN is a blank.</param>
/// <param name="X">The X values by point of a scatter or bubble series, or empty. NaN is a blank.</param>
/// <param name="HasTextX">Whether an X value of the series is not a number; the series then uses its point numbers (FR-CHR-048).</param>
internal sealed record AxisSeriesInput(ReadOnlyMemory<double> Values, ReadOnlyMemory<double> X = default, bool HasTextX = false);

/// <summary>One chart group.</summary>
/// <param name="Series">The visible series.</param>
/// <param name="IsSecondary">Whether the group plots on the secondary axes.</param>
/// <param name="Stacking">How the series add up.</param>
/// <param name="StacksBySign">Whether positive and negative values add up apart: they do for bars, not for lines and areas.</param>
/// <param name="Range">The range to scale for when it is not that of the values, as for statistics of the values or running totals.</param>
internal sealed record AxisGroupInput(IReadOnlyList<AxisSeriesInput> Series, bool IsSecondary = false, AxisStacking Stacking = AxisStacking.None, bool StacksBySign = true, DataRange? Range = null)
{
    /// <summary>Gets the scale of the bubbles of a bubble chart, of which 1 is 100 percent, else 0: the axes have room for the bubbles.</summary>
    internal double BubbleScale { get; init; }
}

/// <summary>One axis of the chart.</summary>
/// <param name="Options">What the chart fixes.</param>
/// <param name="Extent">The room of the axis.</param>
/// <param name="IsDeleted">Whether the axis is not drawn (<c>c:delete</c>). It still scales and positions its series.</param>
internal sealed record AxisInput(AxisScaleOptions Options, AxisExtent Extent, bool IsDeleted = false);

/// <summary>One X axis of the chart.</summary>
/// <param name="Axis">The members that every axis has.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Dates">The dates of the categories of a <see cref="CategoryScaleKind.Date"/> axis. NaN is a blank.</param>
/// <param name="ExtraCount">The number of categories without points that trendlines add to a <see cref="CategoryScaleKind.Text"/> axis.</param>
internal sealed record CategoryAxisInput(AxisInput Axis, CategoryScaleKind Kind = CategoryScaleKind.Text, ReadOnlyMemory<double> Dates = default, int ExtraCount = 0);

/// <summary>The axes and groups of one plot area.</summary>
/// <param name="Groups">The chart groups.</param>
/// <param name="PrimaryCategory">The primary X axis.</param>
/// <param name="PrimaryValue">The primary Y axis.</param>
/// <param name="SecondaryCategory">The secondary X axis, or <see langword="null"/>.</param>
/// <param name="SecondaryValue">The secondary Y axis, or <see langword="null"/>.</param>
/// <param name="SeriesAxis">The depth axis of a 3D chart, or <see langword="null"/>.</param>
/// <param name="Calendar">The date system.</param>
/// <param name="IsRadar">Whether the value axis is the radius of a radar chart.</param>
internal sealed record AxisSetInput(
    IReadOnlyList<AxisGroupInput> Groups,
    CategoryAxisInput PrimaryCategory,
    AxisInput PrimaryValue,
    CategoryAxisInput? SecondaryCategory = null,
    AxisInput? SecondaryValue = null,
    AxisInput? SeriesAxis = null,
    DateSerialCalendar Calendar = default,
    bool IsRadar = false);

/// <summary>An axis with its scale.</summary>
/// <param name="Role">The role.</param>
/// <param name="Scale">The scale, or <see langword="null"/> for an axis of categories or series.</param>
/// <param name="Count">The number of categories or series of an axis without a scale; otherwise 0.</param>
/// <param name="IsDeleted">Whether the axis is not drawn.</param>
/// <param name="DroppedValues">The number of zero and negative values that a logarithmic axis does not show (PS1702).</param>
/// <param name="HasInconsistentBounds">Whether the fixed bounds were ignored, because they do not enclose a range (PS1704).</param>
internal sealed record ResolvedAxis(AxisRole Role, AxisScale? Scale, int Count, bool IsDeleted, int DroppedValues = 0, bool HasInconsistentBounds = false);

/// <summary>The axes of a plot area with their scales.</summary>
/// <param name="PrimaryCategory">The primary X axis.</param>
/// <param name="PrimaryValue">The primary Y axis.</param>
/// <param name="SecondaryCategory">The secondary X axis, or <see langword="null"/>. It positions the secondary series even when it is deleted.</param>
/// <param name="SecondaryValue">The secondary Y axis, or <see langword="null"/>.</param>
/// <param name="SeriesAxis">The depth axis, or <see langword="null"/>.</param>
internal sealed record AxisSet(ResolvedAxis PrimaryCategory, ResolvedAxis PrimaryValue, ResolvedAxis? SecondaryCategory, ResolvedAxis? SecondaryValue, ResolvedAxis? SeriesAxis);

/// <summary>Scales all axes of a plot area (FR-CHR-047, FR-CHR-048).</summary>
internal static class AxisSetBuilder
{
    /// <summary>Scales the axes.</summary>
    internal static AxisSet Build(AxisSetInput input, AxisScalingParameters parameters, ChartLayoutTrace? trace = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(parameters);
        ResolvedAxis primaryCategory = Category(AxisRole.PrimaryCategory, input.PrimaryCategory, input, isSecondary: false, parameters, trace);

        // A secondary axis that is deleted has no layout of its own: its series stand over the primary categories.
        ResolvedAxis? secondaryCategory = input.SecondaryCategory switch
        {
            null => null,
            { Axis.IsDeleted: true, Kind: not CategoryScaleKind.Value } => primaryCategory with { Role = AxisRole.SecondaryCategory, IsDeleted = true, DroppedValues = 0, HasInconsistentBounds = false },
            { } axis => Category(AxisRole.SecondaryCategory, axis, input, isSecondary: true, parameters, trace),
        };
        ResolvedAxis primaryValue = Value(AxisRole.PrimaryValue, input.PrimaryValue, input, isSecondary: false, parameters, trace);

        // PowerPoint draws the series of a deleted secondary value axis on the scale of the primary one, which then covers them too.
        ResolvedAxis? secondaryValue = input.SecondaryValue switch
        {
            null => null,
            { IsDeleted: true } => primaryValue with { Role = AxisRole.SecondaryValue, IsDeleted = true, DroppedValues = 0, HasInconsistentBounds = false },
            { } axis => Value(AxisRole.SecondaryValue, axis, input, isSecondary: true, parameters, trace),
        };
        return new AxisSet(
            primaryCategory,
            primaryValue,
            secondaryCategory,
            secondaryValue,
            input.SeriesAxis is { } series ? new ResolvedAxis(AxisRole.Series, null, SeriesCount(input), series.IsDeleted) : null);
    }

    /// <summary>Gets the X values that a scatter or bubble series is drawn at: its own, or its point numbers from 1 when one of them is not a number or there are none.</summary>
    internal static ReadOnlyMemory<double> EffectiveX(AxisSeriesInput series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (!series.HasTextX && !series.X.IsEmpty)
        {
            return series.X;
        }

        double[] numbers = new double[series.Values.Length];
        for (int i = 0; i < numbers.Length; i++)
        {
            numbers[i] = i + 1;
        }

        return numbers;
    }

    private static ResolvedAxis Category(AxisRole role, CategoryAxisInput axis, AxisSetInput input, bool isSecondary, AxisScalingParameters parameters, ChartLayoutTrace? trace)
    {
        switch (axis.Kind)
        {
            case CategoryScaleKind.Date:
                AxisScaleTrace? decided = trace is null ? null : new AxisScaleTrace();
                AxisScale dates = DateAxisScaler.Scale(axis.Dates.Span, axis.Axis.Options, axis.Axis.Extent, input.Calendar, parameters, decided);
                decided?.AddTo(trace!, role, axis.Axis.Extent, dates, axis.Axis.Options);
                return new ResolvedAxis(role, dates, 0, axis.Axis.IsDeleted, 0, axis.Axis.Options.HasInconsistentBounds);
            case CategoryScaleKind.Value:
                Accumulator values = new(axis.Axis.Options.LogBase is not null);
                foreach (AxisGroupInput group in input.Groups)
                {
                    values.BubbleScale = Math.Max(values.BubbleScale, group.IsSecondary == isSecondary ? group.BubbleScale : 0);
                    foreach (AxisSeriesInput series in group.IsSecondary == isSecondary ? group.Series : [])
                    {
                        values.Add(EffectiveX(series).Span);
                    }
                }

                return Numeric(role, axis.Axis, values, AxisRangeKind.Coordinates, parameters, trace);
            default:
                int count = 0;
                foreach (AxisGroupInput group in input.Groups)
                {
                    foreach (AxisSeriesInput series in group.IsSecondary == isSecondary ? group.Series : [])
                    {
                        count = Math.Max(count, series.Values.Length);
                    }
                }

                return new ResolvedAxis(role, null, count + axis.ExtraCount, axis.Axis.IsDeleted);
        }
    }

    private static ResolvedAxis Value(AxisRole role, AxisInput axis, AxisSetInput input, bool isSecondary, AxisScalingParameters parameters, ChartLayoutTrace? trace)
    {
        Accumulator values = new(axis.Options.LogBase is not null);
        bool isPercent = false;
        foreach (AxisGroupInput group in input.Groups)
        {
            if ((group.IsSecondary && input.SecondaryValue is not { IsDeleted: true }) != isSecondary)
            {
                continue;
            }

            values.BubbleScale = Math.Max(values.BubbleScale, group.BubbleScale);
            if (group.Range is not null)
            {
                isPercent |= group.Stacking == AxisStacking.Percent;
                values.Add(group.Range);
                continue;
            }

            if (group.Stacking == AxisStacking.None)
            {
                foreach (AxisSeriesInput series in group.Series)
                {
                    values.Add(series.Values.Span);
                }

                continue;
            }

            var stack = new ReadOnlyMemory<double>[group.Series.Count];
            for (int i = 0; i < stack.Length; i++)
            {
                stack[i] = group.Series[i].Values;
            }

            isPercent |= group.Stacking == AxisStacking.Percent;
            values.Add(group.Stacking == AxisStacking.Percent ? StackedRangeCalculator.Percent(stack, group.StacksBySign) : StackedRangeCalculator.Stacked(stack, group.StacksBySign));
        }

        CategoryAxisInput category = isSecondary ? input.SecondaryCategory ?? input.PrimaryCategory : input.PrimaryCategory;
        AxisRangeKind kind = isPercent ? AxisRangeKind.Shares
            : input.IsRadar ? AxisRangeKind.Radius
            : category.Kind == CategoryScaleKind.Value ? AxisRangeKind.Coordinates
            : AxisRangeKind.Values;
        return Numeric(role, axis, values, kind, parameters, trace);
    }

    private static ResolvedAxis Numeric(AxisRole role, AxisInput axis, Accumulator values, AxisRangeKind kind, AxisScalingParameters parameters, ChartLayoutTrace? trace)
    {
        AxisScaleTrace? decided = trace is null ? null : new AxisScaleTrace();
        parameters = values.BubbleScale > 0 ? parameters with { BubbleHeadroom = parameters.BubbleHeadroomPerScale * values.BubbleScale } : parameters;
        AxisScale scale = axis.Options.LogBase is null
            ? LinearAxisScaler.Scale(values.Range, axis.Options, axis.Extent, parameters, kind, decided)
            : LogAxisScaler.Scale(values.Range, axis.Options, axis.Extent, parameters, decided);
        decided?.AddTo(trace!, role, axis.Extent, scale, axis.Options);
        return new ResolvedAxis(role, scale, 0, axis.IsDeleted, values.Dropped, axis.Options.HasInconsistentBounds);
    }

    private static int SeriesCount(AxisSetInput input)
    {
        int count = 0;
        foreach (AxisGroupInput group in input.Groups)
        {
            count += group.Series.Count;
        }

        return count;
    }

    /// <summary>Collects the range of an axis, on a logarithmic one of the positive values only.</summary>
    private sealed class Accumulator(bool isLogarithmic)
    {
        internal DataRange? Range { get; private set; }

        internal int Dropped { get; private set; }

        /// <summary>Gets or sets the largest scale of the bubbles, 0 without any.</summary>
        internal double BubbleScale { get; set; }

        internal void Add(ReadOnlySpan<double> values)
        {
            if (!isLogarithmic)
            {
                Range = DataRange.Union(Range, DataRange.Of(values));
                return;
            }

            Range = DataRange.Union(Range, LogAxisScaler.PositiveRange(values, out int dropped));
            Dropped += dropped;
        }

        internal void Add(DataRange? range)
        {
            if (range is { } value)
            {
                Add([value.Minimum, value.Maximum]);
            }
        }
    }
}
