// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>How <see cref="ChartData.Refresh"/> works.</summary>
public sealed record ChartRefreshOptions
{
    /// <summary>Gets a value indicating whether formulas are recalculated first, as the calculation mode of the workbook says. The default is <see langword="true"/>.</summary>
    public bool Recalculate { get; init; } = true;
}
