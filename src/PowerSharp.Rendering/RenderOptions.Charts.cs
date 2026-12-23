// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering;

/// <content>The limits of charts (spec 17 section 8.2) and what they have beyond PowerPoint.</content>
public sealed partial record RenderOptions
{
    /// <summary>Gets the most content of one chart that is drawn. The default is <see cref="ChartRenderLimits.Default"/>.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public ChartRenderLimits ChartLimits
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(ChartLimits));
    } = ChartRenderLimits.Default;

    /// <summary>Gets what charts have that PowerPoint does not draw. The default changes nothing that is seen; tagged output gets descriptions and tables of the data.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public ChartRenderOptions Charts
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Charts));
    } = ChartRenderOptions.Default;

    /// <summary>Gets the options for a format without structure tags, which has no place for a table that is only read out (FR-CHR-197).</summary>
    internal RenderOptions WithoutChartDataTables()
    {
        return Charts.Accessibility.DataTable == HiddenDataTableMode.Off ? this : this with { Charts = Charts with { Accessibility = Charts.Accessibility with { DataTable = HiddenDataTableMode.Off } } };
    }
}
