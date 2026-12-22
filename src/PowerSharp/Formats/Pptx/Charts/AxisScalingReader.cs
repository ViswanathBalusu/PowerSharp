// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads what places the values of an axis: <c>c:scaling</c>, the crossing, the units and <c>c:dispUnits</c> (table 5.7.3, SR-CHM-061 to SR-CHM-063).</summary>
internal static class AxisScalingReader
{
    private const double MinimumLogBase = 2;
    private const double MaximumLogBase = 1000;

    /// <summary>Reads <c>c:scaling</c>. Bounds in the wrong order stay as they are; the effective values take them as automatic.</summary>
    /// <param name="content">The context of the part, on the start tag.</param>
    /// <param name="axis">The axis, which keeps what the scaling has no member for.</param>
    /// <returns>The scaling.</returns>
    public static AxisScaling Read(ChartReadContext content, ChartAxis axis)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(axis);
        var scaling = new AxisScaling();
        content.ReadInto(axis, name =>
        {
            switch (name)
            {
                case "logBase":
                    if (content.PeekDouble() is < MinimumLogBase or > MaximumLogBase)
                    {
                        content.Report(ChartDiagnostics.InvalidChartValue);
                    }

                    scaling = scaling with { LogBase = content.ReadDouble(axis) is { } logBase ? Math.Clamp(logBase, MinimumLogBase, MaximumLogBase) : null };
                    return true;
                case "orientation":
                    scaling = scaling with { Orientation = content.ReadToken(axis, ChartSimpleTypes.AxisOrientations, AxisOrientation.MinMax) };
                    return true;
                case "max":
                    scaling = scaling with { Maximum = content.ReadDouble(axis) };
                    return true;
                case "min":
                    scaling = scaling with { Minimum = content.ReadDouble(axis) };
                    return true;
                default:
                    return false;
            }
        });
        if (!scaling.AreBoundsValid)
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
        }

        return scaling;
    }

    /// <summary>Reads <c>c:crosses</c> or <c>c:crossesAt</c>.</summary>
    /// <param name="content">The context of the part, on the start tag.</param>
    /// <param name="axis">The axis.</param>
    /// <param name="name">The local name.</param>
    /// <returns><see langword="false"/> when the element has no value and is to be kept.</returns>
    public static bool ReadCrossing(ChartReadContext content, ChartAxis axis, string name)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(axis);
        if (name == "crosses")
        {
            axis.Crosses = content.ReadToken(axis, ChartSimpleTypes.AxisCrossings, AxisCrosses.AutoZero);
            return true;
        }

        if (content.PeekDouble() is null)
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
            return false;
        }

        axis.CrossesAt = content.ReadDouble(axis);
        return true;
    }

    /// <summary>Reads a number that has to be greater than zero, such as <c>c:majorUnit</c>.</summary>
    /// <param name="content">The context of the part, on the start tag.</param>
    /// <param name="owner">The element that has the number.</param>
    /// <returns>The number, or <see langword="null"/> when the element has another one and is to be kept.</returns>
    public static double? ReadPositive(ChartReadContext content, ChartElement owner)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.PeekDouble() is > 0)
        {
            return content.ReadDouble(owner);
        }

        content.Report(ChartDiagnostics.InvalidChartValue);
        return null;
    }

    /// <summary>Reads <c>c:dispUnits</c>.</summary>
    /// <param name="content">The context of the part, on the start tag.</param>
    /// <returns>The units.</returns>
    public static DisplayUnits ReadDisplayUnits(ChartReadContext content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var units = new DisplayUnits(null, null, null);
        BuiltInDisplayUnit? builtIn = null;
        double? custom = null;
        ChartTitle? label = null;
        content.ReadElement(units, name =>
        {
            switch (name)
            {
                case "custUnit" when builtIn is null:
                    custom = ReadPositive(content, units);
                    return custom is not null;
                case "builtInUnit" when custom is null:
                    builtIn = content.ReadToken(units, ChartSimpleTypes.DisplayUnits, BuiltInDisplayUnit.Thousands);
                    return true;
                case "dispUnitsLbl":
                    label = ChartTitleMapper.Read(content, hasOverlay: false);
                    return true;
                default:
                    return false;
            }
        });
        units.Load(builtIn, custom, label);
        return units;
    }
}
