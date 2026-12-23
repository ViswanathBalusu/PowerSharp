// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>How <see cref="ChartData.LinkExternalWorkbook"/> works.</summary>
public sealed record ExternalWorkbookLinkOptions
{
    /// <summary>Gets a value indicating whether the linked workbook is opened through the resolver and the caches are written from it. The default is <see langword="true"/>.</summary>
    public bool UpdateChartData { get; init; } = true;

    /// <summary>Gets a value indicating whether an application updates the chart when it opens the presentation (<c>c:autoUpdate</c>).</summary>
    public bool AutoUpdate { get; init; }
}
