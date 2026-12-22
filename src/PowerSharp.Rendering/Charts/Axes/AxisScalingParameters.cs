// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The constants of axis scaling (spec 17 section 6.1). They are data, so that tests and calibration can vary them.</summary>
internal sealed record AxisScalingParameters
{
    /// <summary>Gets the parameters with the defaults of the chapter.</summary>
    internal static AxisScalingParameters Default { get; } = new();

    /// <summary>Gets the share of the largest value that the data range must exceed for the axis to start at zero.</summary>
    internal double ZeroBaselineRatio { get; init; } = 1.0 / 6.0;

    /// <summary>Gets the share of the data range that stays free beyond the data.</summary>
    internal double HeadroomFraction { get; init; } = 0.05;

    /// <summary>Gets the share of the data range that an axis without zero extends towards zero.</summary>
    internal double NarrowRangeExtension { get; init; } = 0.5;

    /// <summary>Gets the mantissas of a round step, ascending, from 1 to below 10.</summary>
    internal IReadOnlyList<double> NiceMantissas { get; init; } = [1, 2, 5];

    /// <summary>Gets the least distance of two major ticks of a vertical axis in line heights.</summary>
    internal double MinMajorSpacingLineHeights { get; init; } = 2.0;

    /// <summary>Gets what the least distance of two major ticks of a horizontal axis adds to the widest label, in em.</summary>
    internal double MinMajorSpacingExtraEm { get; init; } = 1.0;

    /// <summary>Gets the number of minor intervals in a major one.</summary>
    internal int MinorDivisions { get; init; } = 5;

    /// <summary>Gets how often the step grows when rounding the bounds adds too many intervals.</summary>
    internal int MaxRoundingIterations { get; init; } = 3;

    /// <summary>Gets the automatic major units of a date axis in days.</summary>
    internal IReadOnlyList<int> DayUnits { get; init; } = [1, 2, 3, 7, 14];

    /// <summary>Gets the automatic major units of a date axis in months.</summary>
    internal IReadOnlyList<int> MonthUnits { get; init; } = [1, 2, 3, 6];

    /// <summary>Gets the automatic major units of a date axis in years.</summary>
    internal IReadOnlyList<int> YearUnits { get; init; } = [1, 2, 5, 10, 20, 50, 100];
}
