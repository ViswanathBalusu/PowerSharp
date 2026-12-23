// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Where the categories and values of a group are in the chart, in points from its corner. All chart kinds with axes use it, so that bars, lines and points
/// of one category meet.
/// </summary>
internal sealed class GroupAxes
{
    // A place farther away than this is as good as at it: nothing of it is seen, and the paths stay in the range of their numbers.
    private const double MaxDistance = 1e6;

    private readonly ChartRect _plot;
    private readonly ResolvedAxis _category;
    private readonly Axes.AxisScale _values;
    private readonly CategoryAxisMapper _slots;
    private readonly ReadOnlyMemory<double> _dates;
    private readonly DateSerialCalendar _calendar;
    private readonly bool _isReversed;
    private readonly int _first;

    private GroupAxes(ChartFamilyContext context, ResolvedAxis category, Axes.AxisScale values, ChartAxisInput? categoryAxis, ChartAxisInput? valueAxis, bool isSwapped)
    {
        _plot = context.Layout.PlotInner;
        _category = category;
        _values = values;
        IsSwapped = isSwapped;
        _isReversed = category.Scale?.IsReversed ?? categoryAxis?.Options.IsReversed ?? false;
        _calendar = new DateSerialCalendar(context.Input.Date1904);
        IsDate = category.Scale?.BaseTimeUnit is not null;
        _dates = IsDate ? context.Input.CategoryNumbers : default;
        int count = IsDate ? DateAxisScaler.SlotCount(category.Scale!, _calendar) : category.Count;
        _slots = new CategoryAxisMapper(Math.Max(count, 0), isSwapped ? _plot.Height : _plot.Width, (valueAxis ?? categoryAxis)?.CrossBetween ?? CrossBetween.Between, _isReversed);
        _first = category.Scale is null && (!context.Group.IsSecondary || context.Layout.Axes!.SecondaryCategory is null or { IsDeleted: true }) ? context.Input.ExtraCategories.Before : 0;
        Base = AxisCrossing.OnValues(categoryAxis?.Crosses ?? AxisCrosses.AutoZero, categoryAxis?.CrossesAt, values);
    }

    /// <summary>Gets a value indicating whether the categories run from the bottom to the top, as those of horizontal bars.</summary>
    internal bool IsSwapped { get; }

    /// <summary>Gets a value indicating whether the categories are dates.</summary>
    internal bool IsDate { get; }

    /// <summary>Gets the length that belongs to a category, or to one base unit of a date axis.</summary>
    internal double SlotLength => _slots.SlotLength;

    /// <summary>Gets the value where the category axis is, from which bars, areas and drop lines start.</summary>
    internal double Base { get; }

    /// <summary>Gets the length of one value unit in points, or 0 when it has none, as on a logarithmic axis.</summary>
    internal double UnitLength => _values.LogBase is null && _values.Maximum > _values.Minimum ? (IsSwapped ? _plot.Width : _plot.Height) / (_values.Maximum - _values.Minimum) : 0;

    /// <summary>Gets the axes of a group, or <see langword="null"/> when the chart has none.</summary>
    /// <param name="context">The group.</param>
    /// <param name="isSwapped">Whether the categories run upwards when the chart does not have their axis.</param>
    internal static GroupAxes? Create(ChartFamilyContext context, bool isSwapped = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Layout.Axes is not { } axes || context.Layout.PlotInner.IsEmpty)
        {
            return null;
        }

        bool isSecondary = context.Group.IsSecondary;
        ResolvedAxis category = (isSecondary ? axes.SecondaryCategory : null) ?? axes.PrimaryCategory;
        ResolvedAxis value = (isSecondary ? axes.SecondaryValue : null) ?? axes.PrimaryValue;
        if (value.Scale is not { } scale || !(scale.Maximum > scale.Minimum))
        {
            return null;
        }

        ChartAxisInput? categoryAxis = Find(context, isSecondary, AxisRole.SecondaryCategory, AxisRole.PrimaryCategory);
        ChartAxisInput? valueAxis = Find(context, isSecondary, AxisRole.SecondaryValue, AxisRole.PrimaryValue);
        return new GroupAxes(context, category, scale, categoryAxis, valueAxis, categoryAxis is null ? isSwapped : !categoryAxis.IsHorizontal);
    }

    /// <summary>Gets the place of a category along its axis, or NaN for one without a date.</summary>
    /// <param name="index">The 0-based category.</param>
    /// <param name="offset">A distance from the middle of the category towards the next one, in points.</param>
    internal double CategoryAt(int index, double offset = 0)
    {
        int slot = index + _first;
        if (IsDate)
        {
            if (index >= _dates.Length || !double.IsFinite(_dates.Span[index]))
            {
                return double.NaN;
            }

            slot = DateAxisScaler.SlotOf(_dates.Span[index], _category.Scale!, _calendar);
        }

        return Along(_slots.PositionOf(slot) + (_isReversed ? -offset : offset), IsSwapped);
    }

    /// <summary>Gets the place of an X value on the axis of a scatter chart, or NaN when the axis does not show it.</summary>
    internal double XAt(double x, int index)
    {
        return _category.Scale is { BaseTimeUnit: null } scale ? Along(Share(x, scale) * (IsSwapped ? _plot.Height : _plot.Width), IsSwapped) : CategoryAt(index);
    }

    /// <summary>Gets the place of a value along its axis, or NaN for one that a logarithmic axis does not have.</summary>
    internal double ValueAt(double value)
    {
        return Along(Share(value, _values) * (IsSwapped ? _plot.Width : _plot.Height), !IsSwapped);
    }

    /// <summary>Gets the place from which something starts: that of a value, or the near end of a logarithmic axis for one that it does not have.</summary>
    internal double StartAt(double value)
    {
        double place = ValueAt(value);
        return double.IsNaN(place) ? ValueAt(_values.Minimum) : place;
    }

    /// <summary>Moves the middle of something along the category axis so that it does not cross the edges of the plot area.</summary>
    internal double Fit(double middle, double half)
    {
        (double from, double to) = IsSwapped ? (_plot.Y, _plot.Bottom) : (_plot.X, _plot.Right);
        return from + half > to - half ? (from + to) / 2 : Math.Clamp(middle, from + half, to - half);
    }

    /// <summary>Gets the point of a place on each axis.</summary>
    internal Vector2 ToPoint(double category, double value)
    {
        return IsSwapped ? new Vector2((float)value, (float)category) : new Vector2((float)category, (float)value);
    }

    /// <summary>Gets the rectangle between two places on each axis.</summary>
    internal ChartRect ToRect(double category1, double category2, double value1, double value2)
    {
        (double x1, double x2, double y1, double y2) = IsSwapped ? (value1, value2, category1, category2) : (category1, category2, value1, value2);
        return ChartRect.FromEdges(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));
    }

    /// <summary>Gets a value indicating whether a point is in the plot area or on its edge. The symbols of others are not drawn.</summary>
    internal bool Contains(Vector2 point)
    {
        const double Tolerance = 0.001;
        return point.X >= _plot.X - Tolerance && point.X <= _plot.Right + Tolerance && point.Y >= _plot.Y - Tolerance && point.Y <= _plot.Bottom + Tolerance;
    }

    /// <summary>Gets the points of a series in drawing order: by date on a date axis, equal dates as they are in the file.</summary>
    /// <returns>The indices, or <see langword="null"/> when they are in order.</returns>
    internal int[]? GetOrder(int count)
    {
        if (!IsDate)
        {
            return null;
        }

        int[] order = new int[count];
        double[] keys = new double[count];
        bool isSorted = true;
        double last = double.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            order[i] = i;
            keys[i] = i < _dates.Length && double.IsFinite(_dates.Span[i]) ? _dates.Span[i] : last;
            isSorted &= keys[i] >= last;
            last = keys[i];
        }

        if (isSorted)
        {
            return null;
        }

        Array.Sort(order, (a, b) => keys[a].CompareTo(keys[b]) is var result && result != 0 ? result : a.CompareTo(b));
        return order;
    }

    /// <summary>Gets 1 when larger values are farther to the right or below, else -1.</summary>
    internal int Rise => ValueAt(_values.Maximum) >= ValueAt(_values.Minimum) ? 1 : -1;

    /// <summary>Tells whether a value is beyond an end of the value axis.</summary>
    internal bool IsBeyond(double value)
    {
        return value < _values.Minimum || value > _values.Maximum;
    }

    /// <summary>Tells whether an X value is beyond an end of its axis.</summary>
    internal bool IsXBeyond(double x)
    {
        return _category.Scale is { BaseTimeUnit: null } scale && (x < scale.Minimum || x > scale.Maximum);
    }

    /// <summary>Gets a value indicating whether the X axis is logarithmic.</summary>
    internal bool HasLogarithmicX => _category.Scale is { BaseTimeUnit: null, LogBase: not null };

    /// <summary>Gets a value indicating whether the value axis is logarithmic.</summary>
    internal bool HasLogarithmicValues => _values.LogBase is not null;

    /// <summary>Gets the numbers at both ends of the category or X axis, of which <see cref="PlaceOf"/> gets the places.</summary>
    internal (double Least, double Most) GetVisibleX()
    {
        return _category.Scale is { } scale ? (scale.Minimum, scale.Maximum) : (0.5 - _first, _category.Count - _first + 0.5);
    }

    /// <summary>Gets the number of a category that trendlines count with: its date, or its number from 1.</summary>
    internal double GetX(int index)
    {
        return !IsDate ? index + 1 : index < _dates.Length ? _dates.Span[index] : double.NaN;
    }

    /// <summary>Gets the place of a number between two categories, or of an X value.</summary>
    internal double PlaceOf(double x)
    {
        if (_category.Scale is { } scale)
        {
            if (!IsDate)
            {
                return XAt(x, 0);
            }

            // Between the first and the last date the days are taken as equally long, also when a slot is a month.
            double days = scale.Maximum - scale.Minimum;
            double slots = DateAxisScaler.SlotOf(scale.Maximum, scale, _calendar);
            return At(days > 0 ? (x - scale.Minimum) / days * slots : 0);
        }

        return At(x - 1 + _first);

        double At(double slot)
        {
            return Along(_slots.PositionOf(0) + (slot * SlotLength * (_isReversed ? -1 : 1)), IsSwapped);
        }
    }

    private static ChartAxisInput? Find(ChartFamilyContext context, bool isSecondary, AxisRole secondary, AxisRole primary)
    {
        return (isSecondary ? context.Input.FindAxis(secondary) : null) ?? context.Input.FindAxis(primary);
    }

    private static double Share(double value, Axes.AxisScale scale)
    {
        double share = scale.LogBase is null
            ? (value - scale.Minimum) / (scale.Maximum - scale.Minimum)
            : value > 0 ? DeterministicMath.Log(value / scale.Minimum) / DeterministicMath.Log(scale.Maximum / scale.Minimum) : double.NaN;
        return scale.IsReversed ? 1 - share : share;
    }

    // Distances count from the left or from the bottom.
    private double Along(double distance, bool isVertical)
    {
        double place = isVertical ? _plot.Bottom - distance : _plot.X + distance;
        return double.IsNaN(place) ? double.NaN : Math.Clamp(place, -MaxDistance, MaxDistance);
    }
}
