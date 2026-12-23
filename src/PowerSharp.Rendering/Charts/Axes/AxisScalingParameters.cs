// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The constants of axis scaling (spec 17 section 6.1), measured with PowerPoint. They are data, so that tests and calibration can vary them.</summary>
internal sealed record AxisScalingParameters
{
    /// <summary>Gets the parameters with the defaults of the chapter.</summary>
    internal static AxisScalingParameters Default { get; } = new();

    /// <summary>Gets the share of the largest value that the data range must exceed for the axis to start at zero.</summary>
    internal double ZeroBaselineRatio { get; init; } = 1.0 / 6.0;

    /// <summary>Gets the share that stays free beyond the data, of the distance from the data to the opposite end of the axis.</summary>
    internal double HeadroomFraction { get; init; } = 0.05;

    /// <summary>Gets the share of the data range that an axis without zero extends towards zero.</summary>
    internal double NarrowRangeExtension { get; init; } = 0.5;

    /// <summary>Gets the same share for the axes of scatter and bubble charts.</summary>
    internal double CoordinateRangeExtension { get; init; } = 0.05;

    /// <summary>Gets the share of the range with zero that the axes of a bubble chart have free on both sides in addition, for a bubble scale of 100 percent.</summary>
    internal double BubbleHeadroomPerScale { get; init; } = 0.15;

    /// <summary>Gets that share for the scale of the bubbles of the chart, 0 without bubbles.</summary>
    internal double BubbleHeadroom { get; init; }

    /// <summary>Gets the mantissas of a round step, ascending, from 1 to below 10.</summary>
    internal IReadOnlyList<double> NiceMantissas { get; init; } = [1, 2, 5];

    /// <summary>Gets the most major intervals of an automatic unit on a linear axis, however long the axis is.</summary>
    internal int MaxIntervals { get; init; } = 10;

    /// <summary>Gets how many label heights of a vertical axis are not available for major intervals of one label height each.</summary>
    internal int ReservedLabelHeights { get; init; } = 2;

    /// <summary>Gets the least distance of two major ticks of a horizontal axis in em.</summary>
    internal double MinHorizontalSpacingEm { get; init; } = 4.2;

    /// <summary>Gets what every digit before the decimal separator adds to the distance that long numbers need on a horizontal axis, in em.</summary>
    internal double HorizontalSpacingPerDigitEm { get; init; } = 0.7;

    /// <summary>Gets the constant part of the distance that long numbers need on a horizontal axis, in em.</summary>
    internal double HorizontalSpacingOffsetEm { get; init; } = -0.1;

    /// <summary>Gets the part of the length of a horizontal axis that its labels leave unused, in em.</summary>
    internal double HorizontalMarginEm { get; init; } = 1.5;

    /// <summary>Gets the widest fraction of a number that counts when labels are tested for collisions, in em: a separator and two digits.</summary>
    internal double MaxFractionWidthEm { get; init; } = 1.39;

    /// <summary>Gets the number of minor intervals in a major one.</summary>
    internal int MinorDivisions { get; init; } = 5;

    /// <summary>Gets the least distance of two labels of a date axis in em.</summary>
    internal double MinDateSpacingEm { get; init; } = 1.34;

    /// <summary>Gets the least width of a date label in em, which is its line height.</summary>
    internal double MinDateLabelEm { get; init; } = 1.15;

    /// <summary>Gets the number of days for every label that fits side by side from which a date axis counts in months.</summary>
    internal int DaysPerLabelForMonths { get; init; } = 15;

    /// <summary>Gets the number of base units for every label that fits side by side from which a date axis counts in years.</summary>
    internal int SlotsPerLabelForYears { get; init; } = 181;

    /// <summary>Gets the step of the automatic major units of a date axis beyond two days.</summary>
    internal int DaysPerWeek { get; init; } = 7;

    /// <summary>Gets the least distance of all dates in days from which the base unit is a month.</summary>
    internal int MinDaysOfMonthBase { get; init; } = 28;

    /// <summary>Gets the least distance of all dates in days from which the base unit is a year.</summary>
    internal int MinDaysOfYearBase { get; init; } = 365;
}
