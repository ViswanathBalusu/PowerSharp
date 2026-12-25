// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>Where the values, categories, ticks and the crossing axis are along an axis of any kind. Every position is a distance in points from its left or its bottom end.</summary>
internal sealed class AxisPositionMapper
{
    // Marks that are closer to each other cannot be told apart; a chart can have a million categories.
    private const double MinPitch = 0.1;

    private readonly AxisScale? _scale;
    private readonly DateSerialCalendar _calendar;
    private readonly CategoryAxisMapper _slots;
    private readonly double _length;
    private readonly bool _isReversed;

    /// <summary>Initializes the axis.</summary>
    /// <param name="axis">The scaled axis.</param>
    /// <param name="length">Its length in points.</param>
    /// <param name="crossBetween">Whether the crossing axis lies between two categories or on one.</param>
    /// <param name="isReversed">Whether an axis without a scale starts at its far end; a scale knows this itself.</param>
    /// <param name="calendar">The date system.</param>
    internal AxisPositionMapper(ResolvedAxis axis, double length, CrossBetween crossBetween, bool isReversed, DateSerialCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(axis);
        _scale = axis.Scale;
        _length = length;
        _calendar = calendar;
        _isReversed = axis.Scale?.IsReversed ?? isReversed;
        SlotCount = _scale switch
        {
            null => axis.Count,
            { BaseTimeUnit: not null } => DateAxisScaler.SlotCount(_scale, calendar),
            _ => 0,
        };
        _slots = new CategoryAxisMapper(SlotCount, length, crossBetween, _isReversed);
    }

    /// <summary>Gets the number of categories, or of the base units of a date axis; 0 for an axis of values.</summary>
    internal int SlotCount { get; }

    /// <summary>Gets a value indicating whether each category has a slot of its own around it.</summary>
    internal bool IsBetween => SlotCount > 0 && _slots.IsBetween;

    internal double SlotLength => _slots.SlotLength;

    internal bool IsReversed => _isReversed;

    /// <summary>Gets the position of a value, or of the middle of the slot of a date.</summary>
    internal double PositionOf(double value)
    {
        if (_scale is not { } scale)
        {
            return _slots.PositionOf((int)value);
        }

        if (scale.BaseTimeUnit is not null)
        {
            return _slots.PositionOf(DateAxisScaler.SlotOf(value, scale, _calendar));
        }

        double share = scale.LogBase is null
            ? (value - scale.Minimum) / (scale.Maximum - scale.Minimum)
            : DeterministicMath.Log(value / scale.Minimum) / DeterministicMath.Log(scale.Maximum / scale.Minimum);
        share = double.IsFinite(share) ? share : 0;
        return _length * (_isReversed ? 1 - share : share);
    }

    /// <summary>Gets the position of the boundary before a category; that behind the last one has the number of categories as its index.</summary>
    internal double BoundaryOf(int index)
    {
        return _slots.BoundaryOf(index);
    }

    /// <summary>Gets where another axis crosses this one.</summary>
    /// <param name="crosses">The rule of the axis that crosses.</param>
    /// <param name="crossesAt">Its value.</param>
    internal double CrossingOf(AxisCrosses crosses, double? crossesAt)
    {
        if (_scale is not { } scale)
        {
            return SlotCount == 0 ? (_isReversed ? _length : 0) : _slots.PositionOf(AxisCrossing.OnCategories(crosses, crossesAt, SlotCount));
        }

        double value = AxisCrossing.OnValues(crosses, crossesAt, scale);
        if (scale.BaseTimeUnit is null)
        {
            return PositionOf(value);
        }

        int slot = DateAxisScaler.SlotOf(value, scale, _calendar);
        return _slots.BoundaryOf(crosses == AxisCrosses.Maximum && IsBetween ? SlotCount : slot);
    }

    /// <summary>Gets the values of the labels of an axis with a scale.</summary>
    internal double[] GetTickValues()
    {
        return _scale switch
        {
            null => [],
            { BaseTimeUnit: not null } => DateAxisScaler.MajorTicks(_scale, _calendar),
            { LogBase: not null } => LogAxisScaler.MajorTicks(_scale),
            _ => NiceNumbers.Ticks(_scale.Minimum, _scale.Maximum, _scale.MajorUnit),
        };
    }

    /// <summary>Gets the first category with points. PowerPoint counts the intervals between marks and labels from it, also when a trendline adds categories before it.</summary>
    internal int First { get; init; }

    /// <summary>Gets the positions of the major marks: the ticks of values, or the boundaries of the slots of categories, which are the categories themselves when nothing is between them.</summary>
    /// <param name="skip">The distance in categories, or <see langword="null"/> for every one.</param>
    internal double[] GetMajorMarks(int? skip)
    {
        return _scale switch
        {
            null => _slots.TickPositions(GetStep(skip), First),
            { BaseTimeUnit: not null } => GetDateMarks((int)_scale.MajorUnit, _scale.MajorTimeUnit),
            _ => Array.ConvertAll(GetTickValues(), PositionOf),
        };
    }

    /// <summary>Gets the positions of the minor marks; between categories they are in the middle of two major ones.</summary>
    /// <param name="skip">The distance of the major marks in categories, or <see langword="null"/> for every one.</param>
    internal double[] GetMinorMarks(int? skip)
    {
        switch (_scale)
        {
            case null:
                double[] major = GetMajorMarks(skip);
                double[] minor = new double[Math.Max(0, major.Length - 1)];
                for (int i = 0; i < minor.Length; i++)
                {
                    minor[i] = (major[i] + major[i + 1]) / 2;
                }

                return minor;
            case { BaseTimeUnit: not null }:
                return GetDateMarks((int)_scale.MinorUnit, _scale.MinorTimeUnit);
            case { LogBase: not null }:
                return Array.ConvertAll(LogAxisScaler.MinorTicks(_scale), PositionOf);
            default:
                return Array.ConvertAll(NiceNumbers.Ticks(_scale.Minimum, _scale.Maximum, _scale.MinorUnit), PositionOf);
        }
    }

    /// <summary>Gets the smallest step at which marks can be told apart, at least the wanted one.</summary>
    internal int GetStep(int? wanted)
    {
        double least = SlotLength > 0 ? Math.Ceiling(MinPitch / SlotLength) : SlotCount;
        return (int)Math.Clamp(Math.Max(wanted ?? 1, least), 1, Math.Max(SlotCount, 1));
    }

    // A date has its mark where its slot begins, and the axis one at its end when a step ends there.
    private double[] GetDateMarks(int step, TimeUnit? unit)
    {
        AxisScale scale = _scale!;
        var marks = new List<double>();
        int last = IsBetween ? SlotCount : SlotCount - 1;
        double previous = double.NaN;
        for (long i = 0; marks.Count < NiceNumbers.MaxTicks; i++)
        {
            if (_calendar.Add((int)scale.Minimum, i * Math.Max(step, 1), unit ?? TimeUnit.Days) is not { } date || DateAxisScaler.SlotOf(date, scale, _calendar) is var slot && slot > last)
            {
                break;
            }

            double position = _slots.BoundaryOf(slot);
            if (!(Math.Abs(position - previous) < MinPitch))
            {
                marks.Add(position);
                previous = position;
            }
        }

        return [.. marks];
    }
}
