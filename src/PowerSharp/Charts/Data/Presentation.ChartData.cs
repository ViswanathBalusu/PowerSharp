// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Charts;
using PowerSharp.Primitives.Resources;

namespace PowerSharp;

/// <content>What the charts of the presentation need beside their parts.</content>
public sealed partial class Presentation
{
    /// <summary>Gets or sets the resolver of the load, which alone reaches the workbook of a link (FR-CHM-902).</summary>
    internal IResourceResolver? ChartResources { get; set; }

    /// <summary>Gets the chart data whose caches are older than their cells.</summary>
    internal HashSet<ChartData> StaleChartData { get; } = [];
}
