// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Operations;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// The style parts of a classic chart on save (SR-CHM-092). Parts that were read are copied as they are; one whose model changed is written again; a new chart gets the parts of
/// PowerSharp when style parts are written.
/// </summary>
internal static class ChartStylePartSaver
{
    /// <summary>Writes the parts of a chart. The style comes before the colors, and both come before the workbook (SR-CHM-006).</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="own">The relationships of the chart part.</param>
    /// <param name="parts">The parts of the save.</param>
    /// <param name="writeDefaults">Whether a new chart gets style parts.</param>
    public static void Write(Chart chart, RelationshipCollection own, ClonedParts parts, bool writeDefaults)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(parts);
        bool isNew = chart.Parts is null && writeDefaults;
        Save(ChartRelationshipTypes.ChartStyle, chart.StylePart is { } style ? ChartStylePartMapper.Write(style) : null, PartKind.ChartStyle, "application/vnd.ms-office.chartstyle+xml", DefaultChartStyleParts.Style);
        Save(ChartRelationshipTypes.ChartColorStyle, chart.ColorStylePart is { } colors ? ChartColorStylePartMapper.Write(colors) : null, PartKind.ChartColorStyle, "application/vnd.ms-office.chartcolorstyle+xml", DefaultChartStyleParts.Colors);

        void Save(string type, byte[]? changed, PartKind kind, string contentType, byte[] added)
        {
            Relationship? existing = own.FirstOrDefault(relationship => relationship.Type == type);
            if (existing is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } && parts.Contains(target))
            {
                if (changed is not null)
                {
                    _ = parts.SetContent(target, changed);
                }
            }
            else if (existing is null && isNew)
            {
                _ = own.AddInternal(type, parts.Add(kind, contentType, "xml", added));
            }
        }
    }

    /// <summary>Writes the theme override of a chart when it is new or differs from the one that was read; an unchanged part is copied as it is (SR-CHM-003).</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="own">The relationships of the chart part.</param>
    /// <param name="parts">The parts of the save.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="chartPart">The chart part, for diagnostics.</param>
    public static void WriteThemeOverride(Chart chart, RelationshipCollection own, ClonedParts parts, OperationScope scope, PartName chartPart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(parts);
        if (chart.ThemeOverride is not { } themeOverride || themeOverride.IsEmpty)
        {
            return;
        }

        string type = PptxPartTable.Get(PartKind.ThemeOverride).RelationshipTypes[0];
        byte[] content = ChartThemeOverrideMapper.Write(themeOverride, scope, chartPart.Value);
        Relationship? existing = own.FirstOrDefault(relationship => relationship.Type == type);
        if (existing is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } && parts.Contains(target))
        {
            if (!content.AsSpan().SequenceEqual(chart.ThemeOverrideAsRead))
            {
                _ = parts.SetContent(target, content);
            }
        }
        else if (existing is null)
        {
            _ = own.AddInternal(type, parts.Add(PartKind.ThemeOverride, PptxPartTable.Get(PartKind.ThemeOverride).WriteContentType!, "xml", content));
        }
    }
}
