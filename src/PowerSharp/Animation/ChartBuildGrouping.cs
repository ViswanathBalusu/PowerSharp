// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>Which parts of a chart an effect animates (FR-ANI-145).</summary>
public enum ChartBuildGrouping
{
    /// <summary>A series.</summary>
    Series,

    /// <summary>A category.</summary>
    Category,
}

/// <summary>In which order the single points of a chart come in (FR-ANI-145).</summary>
public enum ChartElementGrouping
{
    /// <summary>The points of one series after the other.</summary>
    PointInSeries,

    /// <summary>The points of one category after the other.</summary>
    PointInCategory,
}
