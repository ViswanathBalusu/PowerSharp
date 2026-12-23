// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Charts.Styles;

/// <summary>Charts with a number of series, for the style operations.</summary>
internal static class StyleCharts
{
    public static Chart Series(int count, ChartType type = ChartType.ClusteredColumn)
    {
        ChartSampleSeries[] series = [.. Enumerable.Range(1, count).Select(static index => new ChartSampleSeries("S" + index, [1, 2]))];
        return DataCharts.New(type, new ChartSampleData(series) { Levels = [["a", "b"]] });
    }
}
