// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes the workbooks of charts that are written (FR-CHM-280 to FR-CHM-282, FR-CHM-412). One that was not changed keeps its bytes.</summary>
internal static class ChartWorkbookSaver
{
    /// <summary>Writes the workbook of a chart when it is new or changed.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="own">The relationships of its part.</param>
    /// <param name="parts">The parts of the save.</param>
    /// <param name="scope">The save.</param>
    /// <returns>The relationship of the workbook, or <see langword="null"/> when there is none.</returns>
    public static string? Write(Chart chart, RelationshipCollection own, ClonedParts parts, OperationScope scope)
    {
        ChartData data = chart.Data;
        if (data.SourceKind == ChartDataSourceKind.None)
        {
            return null;
        }

        Relationship? existing = own.FirstOrDefault(static relationship => ChartRelationshipTypes.Translate(relationship.Type) is ChartRelationshipTypes.Package or ChartRelationshipTypes.OleObject);
        byte[]? content = data.WriteChangedWorkbook(scope) ?? (existing is null ? data.ReadWorkbookBytes() : null);
        if (content is null || !ChartPartFamilies.TryGetWorkbook(data.WorkbookFormat ?? WorkbookFormat.Xlsx, out ChartPartFamilyRow? family))
        {
            return existing?.Id;
        }

        // A part that another chart has written in this save is that chart's.
        if (existing is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } && parts.Contains(target) && parts.GetWritten(target) is null && parts.SetContent(target, content))
        {
            return existing.Id;
        }

        PartName name = parts.AddChartWorkbook(family.Family, family.ContentType!, content);
        return own.AddInternal(ChartRelationshipTypes.Package, name).Id;
    }
}
