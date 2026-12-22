// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>What a chart fixes about an axis. A member that is <see langword="null"/> is automatic.</summary>
internal sealed record AxisScaleOptions
{
    /// <summary>Gets the options of an axis that is automatic in everything.</summary>
    internal static AxisScaleOptions Automatic { get; } = new();

    /// <summary>Gets the smallest value (<c>c:min</c>).</summary>
    internal double? Minimum { get; init; }

    /// <summary>Gets the largest value (<c>c:max</c>).</summary>
    internal double? Maximum { get; init; }

    /// <summary>Gets the major unit (<c>c:majorUnit</c>).</summary>
    internal double? MajorUnit { get; init; }

    /// <summary>Gets the minor unit (<c>c:minorUnit</c>).</summary>
    internal double? MinorUnit { get; init; }

    /// <summary>Gets the base of a logarithmic axis (<c>c:logBase</c>), or <see langword="null"/> for a linear one.</summary>
    internal double? LogBase { get; init; }

    /// <summary>Gets a value indicating whether the axis runs from its maximum to its minimum (<c>c:orientation</c>).</summary>
    internal bool IsReversed { get; init; }

    /// <summary>Gets the base unit of a date axis (<c>c:baseTimeUnit</c>).</summary>
    internal TimeUnit? BaseTimeUnit { get; init; }

    /// <summary>Gets the unit that the major unit of a date axis counts (<c>c:majorTimeUnit</c>).</summary>
    internal TimeUnit? MajorTimeUnit { get; init; }

    /// <summary>Gets the unit that the minor unit of a date axis counts (<c>c:minorTimeUnit</c>).</summary>
    internal TimeUnit? MinorTimeUnit { get; init; }

    /// <summary>Gets the divisor of the labels (<c>c:dispUnits</c>).</summary>
    internal double DisplayUnitDivisor { get; init; } = 1;

    /// <summary>Gets a value indicating whether both bounds are fixed but do not enclose a range (FR-CHR-037).</summary>
    internal bool HasInconsistentBounds => Minimum is { } minimum && Maximum is { } maximum && !(minimum < maximum);
}

/// <summary>What the numbers of an axis are, which decides how it extends beyond them.</summary>
internal enum AxisRangeKind
{
    /// <summary>The values of bars, lines and areas.</summary>
    Values = 0,

    /// <summary>The coordinates of a scatter or bubble chart, on either axis.</summary>
    Coordinates = 1,

    /// <summary>The radius of a radar chart, which has no headroom.</summary>
    Radius = 2,

    /// <summary>The shares of a group that is stacked to 100 percent, which have no headroom.</summary>
    Shares = 3,
}

/// <summary>The room that an axis has.</summary>
/// <param name="Length">
/// The length in points. For a value axis it is that of the plot area with its axis labels, so the chart area less its margins, title and legend: PowerPoint chooses the units before it knows the size of the labels.
/// For a date axis it is the length of the axis itself.
/// </param>
/// <param name="LabelExtent">The size of a tick label along the axis in points: the line height for a vertical axis, the width of the widest line of a label for a horizontal date axis. A horizontal value axis does not use it.</param>
/// <param name="IsHorizontal">Whether the axis runs from left to right.</param>
/// <param name="FontSize">The size of the label font in points.</param>
internal readonly record struct AxisExtent(double Length, double LabelExtent, bool IsHorizontal, double FontSize)
{
    /// <summary>Gets the function that measures the label of a value in points, or <see langword="null"/>. A horizontal value axis doubles its unit until the labels do not collide.</summary>
    internal Func<double, double>? LabelWidth { get; init; }
}

/// <summary>The resolved scale of an axis (spec 17 section 3.3).</summary>
/// <param name="Minimum">The smallest value.</param>
/// <param name="Maximum">The largest value.</param>
/// <param name="MajorUnit">The distance of the major ticks; on a logarithmic axis the factor between them.</param>
/// <param name="MinorUnit">The distance of the minor ticks; on a logarithmic axis the factor that names them.</param>
/// <param name="LogBase">The base of a logarithmic axis, or <see langword="null"/>.</param>
/// <param name="IsReversed">Whether the axis runs from its maximum to its minimum.</param>
/// <param name="BaseTimeUnit">The base unit of a date axis, or <see langword="null"/>.</param>
/// <param name="MajorTimeUnit">The unit of <paramref name="MajorUnit"/> on a date axis, or <see langword="null"/>.</param>
/// <param name="MinorTimeUnit">The unit of <paramref name="MinorUnit"/> on a date axis, or <see langword="null"/>.</param>
/// <param name="DisplayUnitDivisor">The divisor of the labels.</param>
/// <param name="MinimumIsAuto">Whether the minimum is automatic.</param>
/// <param name="MaximumIsAuto">Whether the maximum is automatic.</param>
/// <param name="MajorUnitIsAuto">Whether the major unit is automatic.</param>
/// <param name="MinorUnitIsAuto">Whether the minor unit is automatic.</param>
internal sealed record AxisScale(
    double Minimum,
    double Maximum,
    double MajorUnit,
    double MinorUnit,
    double? LogBase = null,
    bool IsReversed = false,
    TimeUnit? BaseTimeUnit = null,
    TimeUnit? MajorTimeUnit = null,
    TimeUnit? MinorTimeUnit = null,
    double DisplayUnitDivisor = 1,
    bool MinimumIsAuto = true,
    bool MaximumIsAuto = true,
    bool MajorUnitIsAuto = true,
    bool MinorUnitIsAuto = true);
