// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>The namespaces of chart parts and of the blocks around extended charts (spec 16 table 5.2.2, SR-CHM-085).</summary>
internal static class ChartExNamespaces
{
    /// <summary>The namespace of classic charts (<c>c</c>).</summary>
    public const string C = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    /// <summary>The Office 2010 chart namespace (<c>c14</c>).</summary>
    public const string C14 = "http://schemas.microsoft.com/office/drawing/2007/8/2/chart";

    /// <summary>The Office 2013 chart namespace (<c>c15</c>).</summary>
    public const string C15 = "http://schemas.microsoft.com/office/drawing/2012/chart";

    /// <summary>The Office 2016 chart namespace (<c>c16</c>).</summary>
    public const string C16 = "http://schemas.microsoft.com/office/drawing/2014/chart";

    /// <summary>The namespace of chart style parts (<c>cs</c>).</summary>
    public const string Cs = "http://schemas.microsoft.com/office/drawing/2012/chartStyle";

    /// <summary>The namespace of extended charts (<c>cx</c>).</summary>
    public const string Cx = "http://schemas.microsoft.com/office/drawing/2014/chartex";

    private const string Cx1 = "http://schemas.microsoft.com/office/drawing/2015/9/8/chartex";
    private const string Cx2 = "http://schemas.microsoft.com/office/drawing/2015/10/21/chartex";
    private const string Cx4 = "http://schemas.microsoft.com/office/drawing/2016/5/10/chartex";

    /// <summary>Gets the namespaces that the model covers, for the choice between the branches of <c>mc:AlternateContent</c>.</summary>
    public static ImmutableArray<string> Understood { get; } =
    [
        C,
        C14,
        C15,
        C16,
        Cs,
        Cx,
        Cx1,
        Cx2,
        "http://schemas.microsoft.com/office/drawing/2016/5/9/chartex",
        Cx4,
        "http://schemas.microsoft.com/office/drawing/2016/5/11/chartex",
        "http://schemas.microsoft.com/office/drawing/2016/5/12/chartex",
        "http://schemas.microsoft.com/office/drawing/2016/5/13/chartex",
        "http://schemas.microsoft.com/office/drawing/2016/5/14/chartex",
    ];

    /// <summary>Gets what the <c>mc:Choice</c> of a chart that was read without a block requires.</summary>
    /// <param name="layout">The layout of the chart, or <see langword="null"/>.</param>
    /// <returns>The prefix and the namespace.</returns>
    public static (string Prefix, string NamespaceUri) GetRequired(ExtendedChartLayout? layout)
    {
        return layout switch
        {
            ExtendedChartLayout.Funnel => ("cx2", Cx2),
            ExtendedChartLayout.RegionMap => ("cx4", Cx4),
            _ => ("cx1", Cx1),
        };
    }
}
