// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads and writes <c>c:legend</c> (table 5.8.2, SR-CHM-071).</summary>
internal static class LegendMapper
{
    private static readonly ChartSchema s_legend = new("legendPos", "legendEntry", "layout", "overlay", "spPr", "txPr");
    private static readonly ChartSchema s_entry = new("idx", "delete|txPr");

    /// <summary>Reads the legend.</summary>
    /// <param name="content">The context of the part, on the start tag.</param>
    /// <returns>The legend.</returns>
    public static Legend Read(ChartReadContext content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var legend = new Legend();
        content.ReadElement(legend, name =>
        {
            switch (name)
            {
                case "legendPos":
                    legend.Position = content.ReadToken(legend, ChartSimpleTypes.LegendPositions, LegendPosition.Right);
                    return true;
                case "legendEntry":
                    ReadEntry(content, legend);
                    return true;
                case "layout":
                    legend.Layout = ManualLayoutMapper.Read(content, legend);
                    return true;
                case "overlay":
                    legend.Overlay = content.ReadBoolean(legend);
                    return true;
                case "spPr":
                    return content.ReadFormat(legend.Format);
                case "txPr":
                    return ChartTextMapper.ReadFormat(content, legend.TextFormat);
                default:
                    return false;
            }
        });
        return legend;
    }

    /// <summary>Reports the entries that the legend does not have (PS1624), once the whole chart is read.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="chart">The chart.</param>
    public static void CheckEntries(ChartReadContext content, Chart chart)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(chart);
        if (chart.Legend is not { OverrideList.All: { Count: > 0 } entries } legend || !IsEnumerable(chart))
        {
            return;
        }

        int count = legend.GetEntries().Count;
        for (int position = 0; position < entries.Count; position++)
        {
            if (entries[position].Index >= count)
            {
                content.Report(ChartDiagnostics.LegendEntryIndexOutOfRange, string.Create(CultureInfo.InvariantCulture, $"/c:chartSpace/c:chart/c:legend/c:legendEntry[{position + 1}]"));
            }
        }
    }

    /// <summary>Adds the legend.</summary>
    /// <param name="children">The children of <c>c:chart</c>.</param>
    /// <param name="legend">The legend, or <see langword="null"/>.</param>
    public static void Add(ChartChildren children, Legend? legend)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (legend is null)
        {
            return;
        }

        children.Element("legend", legend, s_legend, own =>
        {
            own.Token("legendPos", legend.Position, ChartSimpleTypes.LegendPositions);
            foreach (LegendEntry entry in legend.OverrideList.All)
            {
                if (((ISparseChartElement)entry).IsDeclared || !entry.ReadChildren.IsEmpty)
                {
                    own.Element("legendEntry", entry, s_entry, content => AddEntry(content, entry));
                }
            }

            ManualLayoutMapper.Add(own, legend.Layout);
            own.Boolean("overlay", legend.Overlay);
            own.Format(legend.Format);
            ChartTextMapper.AddFormat(own, legend.TextFormat);
        });
    }

    private static void ReadEntry(ChartReadContext content, Legend legend)
    {
        var entry = new LegendEntry(-1);
        int? index = null;
        bool isRead = false;
        content.ReadElement(entry, name =>
        {
            switch (name)
            {
                case "idx":
                    index = content.ReadIndex(entry);
                    return true;
                case "delete" when !isRead:
                    isRead = true;
                    entry.IsDeleted = content.ReadBoolean(entry);
                    return true;
                case "txPr" when !isRead:
                    isRead = true;
                    return ChartTextMapper.ReadFormat(content, entry.GetOrCreateTextFormat());
                default:
                    return false;
            }
        });
        if (index is { } position)
        {
            entry.LoadIndex(position);
            if (legend.OverrideList.Add(entry))
            {
                return;
            }
        }

        // The entry has no index, or an earlier one has it.
        content.Report(ChartDiagnostics.InvalidChartValue);
    }

    // The two members are a choice; the format of an entry that is not drawn has no effect.
    private static void AddEntry(ChartChildren children, LegendEntry entry)
    {
        children.Integer("idx", entry.Index);
        if (entry.IsDeleted || entry.TextFormat is not { IsPresent: true } format)
        {
            children.Boolean("delete", entry.IsDeleted);
        }
        else
        {
            ChartTextMapper.AddFormat(children, format);
        }
    }

    // The bands of a surface chart come from the scale of its axis, and trendlines are kept without being read until S16.12; their entries are not known here.
    private static bool IsEnumerable(Chart chart)
    {
        return chart.Series.Count > 0
            && chart.PlotArea.Groups.All(static group => group.Kind is not (ChartGroupKind.Surface or ChartGroupKind.Surface3D))
            && chart.Series.All(static series => series.Preserved.All(static payload => payload.LocalName != "trendline"));
    }
}
