// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>The kind of an axis, which names its element.</summary>
public enum AxisKind
{
    /// <summary>Categories (<c>c:catAx</c>).</summary>
    Category = 0,

    /// <summary>Numbers (<c>c:valAx</c>).</summary>
    Value = 1,

    /// <summary>Dates (<c>c:dateAx</c>).</summary>
    Date = 2,

    /// <summary>The series of a 3D chart (<c>c:serAx</c>).</summary>
    Series = 3,
}

/// <summary>The side of the plot area that an axis is on (<c>c:axPos</c>).</summary>
public enum AxisPosition
{
    /// <summary>The bottom.</summary>
    Bottom = 0,

    /// <summary>The left.</summary>
    Left = 1,

    /// <summary>The right.</summary>
    Right = 2,

    /// <summary>The top.</summary>
    Top = 3,
}

/// <summary>The direction of an axis (<c>c:orientation</c>).</summary>
public enum AxisOrientation
{
    /// <summary>From the minimum to the maximum.</summary>
    MinMax = 0,

    /// <summary>From the maximum to the minimum.</summary>
    MaxMin = 1,
}

/// <summary>How a tick mark is drawn (<c>c:majorTickMark</c>, <c>c:minorTickMark</c>).</summary>
public enum TickMark
{
    /// <summary>Across the axis.</summary>
    Cross = 0,

    /// <summary>Inside the plot area.</summary>
    Inside = 1,

    /// <summary>Not at all.</summary>
    None = 2,

    /// <summary>Outside the plot area.</summary>
    Outside = 3,
}

/// <summary>Where the tick labels are (<c>c:tickLblPos</c>).</summary>
public enum TickLabelPosition
{
    /// <summary>At the high end of the crossing axis.</summary>
    High = 0,

    /// <summary>At the low end of the crossing axis.</summary>
    Low = 1,

    /// <summary>Next to the axis.</summary>
    NextTo = 2,

    /// <summary>Nowhere.</summary>
    None = 3,
}

/// <summary>Where an axis crosses the other one (<c>c:crosses</c>, <c>c:crossesAt</c>).</summary>
public enum AxisCrosses
{
    /// <summary>At zero, or at the end that is nearest to it.</summary>
    AutoZero = 0,

    /// <summary>At the maximum.</summary>
    Maximum = 1,

    /// <summary>At the minimum.</summary>
    Minimum = 2,

    /// <summary>At <see cref="ChartAxis.CrossesAt"/>.</summary>
    Value = 3,
}

/// <summary>Where a value axis crosses the categories (<c>c:crossBetween</c>).</summary>
public enum CrossBetween
{
    /// <summary>Between two categories.</summary>
    Between = 0,

    /// <summary>In the middle of a category.</summary>
    MidpointOfCategory = 1,
}

/// <summary>The alignment of the labels of a category axis (<c>c:lblAlgn</c>).</summary>
public enum LabelAlignment
{
    /// <summary>Centered.</summary>
    Center = 0,

    /// <summary>Left.</summary>
    Left = 1,

    /// <summary>Right.</summary>
    Right = 2,
}

/// <summary>A unit of a date axis.</summary>
public enum TimeUnit
{
    /// <summary>Days.</summary>
    Days = 0,

    /// <summary>Months.</summary>
    Months = 1,

    /// <summary>Years.</summary>
    Years = 2,
}

/// <summary>A display unit of a value axis (<c>c:builtInUnit</c>).</summary>
public enum BuiltInDisplayUnit
{
    /// <summary>100.</summary>
    Hundreds = 0,

    /// <summary>1,000.</summary>
    Thousands = 1,

    /// <summary>10,000.</summary>
    TenThousands = 2,

    /// <summary>100,000.</summary>
    HundredThousands = 3,

    /// <summary>1,000,000.</summary>
    Millions = 4,

    /// <summary>10,000,000.</summary>
    TenMillions = 5,

    /// <summary>100,000,000.</summary>
    HundredMillions = 6,

    /// <summary>1,000,000,000.</summary>
    Billions = 7,

    /// <summary>1,000,000,000,000.</summary>
    Trillions = 8,

    /// <summary>Percent. Only the second axis of a Pareto chart has it.</summary>
    Percentage = 9,
}
