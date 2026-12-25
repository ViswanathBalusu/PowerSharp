// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>A chart in a <see cref="WorkbookView"/>.</summary>
/// <param name="Index">The zero-based position among the charts of its sheet.</param>
/// <param name="Name">The name of the chart.</param>
/// <param name="Kind">What the chart is, for example <c>bar</c> or <c>waterfall</c>; <c>combo</c> when it has several kinds.</param>
/// <param name="AnchorRange">The cells that the chart covers, for example <c>E2:L16</c>, or <see langword="null"/> when it is not bound to cells.</param>
public sealed record WorkbookChartView(int Index, string Name, string Kind, string? AnchorRange);

/// <summary>A worksheet or chart sheet in a <see cref="WorkbookView"/>.</summary>
/// <param name="Name">The name of the sheet.</param>
/// <param name="Kind">What the sheet is.</param>
/// <param name="Visibility">Whether the sheet is shown.</param>
/// <param name="UsedRange">The rectangle that holds every cell in use, for example <c>A1:D20</c>, or <see langword="null"/> when no cell is.</param>
/// <param name="RowCount">The number of rows of <paramref name="UsedRange"/>.</param>
/// <param name="ColumnCount">The number of columns of <paramref name="UsedRange"/>.</param>
/// <param name="Charts">The charts in the order of the drawing.</param>
public sealed record WorkbookSheetView(
    string Name, WorksheetKind Kind, SheetVisibility Visibility, string? UsedRange, int RowCount, int ColumnCount, IReadOnlyList<WorkbookChartView> Charts);

/// <summary>A defined name in a <see cref="WorkbookView"/>.</summary>
/// <param name="Name">The name.</param>
/// <param name="Scope">The name of the worksheet that the name belongs to, or <see langword="null"/> when it belongs to the workbook.</param>
/// <param name="Reference">What the name stands for: a reference, a value or a formula.</param>
/// <param name="Hidden">Whether the application does not list the name.</param>
public sealed record WorkbookNameView(string Name, string? Scope, string Reference, bool Hidden);

/// <summary>A table of a worksheet in a <see cref="WorkbookView"/>.</summary>
/// <param name="Name">The name that references use, for example in <c>Table1[#All]</c>.</param>
/// <param name="Range">The cells with the worksheet, for example <c>Sheet1!A1:D20</c>.</param>
/// <param name="HasHeaderRow">Whether the first row names the columns.</param>
public sealed record WorkbookTableView(string Name, string Range, bool HasHeaderRow);

/// <summary>What is in a workbook, for choosing a range or a chart to import (spec 31 FR-IMP-424, FR-IMP-478).</summary>
/// <remarks>The text in it comes from the workbook and is not to be trusted. <see cref="ToJson"/> writes the same text for the same workbook.</remarks>
/// <param name="Sheets">The worksheets and chart sheets in the order of the workbook.</param>
/// <param name="DefinedNames">The defined names in the order of the workbook.</param>
/// <param name="Tables">The tables in the order of the worksheets.</param>
public sealed record WorkbookView(IReadOnlyList<WorkbookSheetView> Sheets, IReadOnlyList<WorkbookNameView> DefinedNames, IReadOnlyList<WorkbookTableView> Tables)
{
    /// <summary>
    /// Writes the view as JSON with camelCase names, in the order of the properties and without white space. Everything outside of basic Latin, control characters and the
    /// characters that matter in HTML are written as escapes (spec 38 section 5.4).
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, WorkbookJsonContext.Default.WorkbookView);
    }
}

/// <summary>The source-generated JSON contract of <see cref="WorkbookView"/>, safe for NativeAOT and trimming. Every property is written, also a <see langword="null"/> one.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WorkbookView))]
internal sealed partial class WorkbookJsonContext : JsonSerializerContext;

/// <content>The view for agents.</content>
public sealed partial class Workbook
{
    /// <summary>Lists what is in the workbook. The cells of every worksheet are read for it.</summary>
    /// <returns>The view, which is JSON with <see cref="WorkbookView.ToJson"/>.</returns>
    public WorkbookView Describe()
    {
        return Read(() => new WorkbookView(
            [.. _sheets.Select(DescribeSheet)],
            [.. _names.Select(name => new WorkbookNameView(name.Name, name.LocalSheetIndex is { } index ? _sheets[index].Name : null, name.Formula, name.Hidden))],
            [.. _sheets.SelectMany(static sheet => sheet.Cells?.Tables ?? []).Select(static table => new WorkbookTableView(
                table.DisplayName,
                CellReferenceFormatter.Format(table.Range),
                table.HeaderRowCount > 0))]));
    }

    private static WorkbookSheetView DescribeSheet(WorkbookSheet sheet)
    {
        GridRange? used = sheet.Cells?.UsedRange is { } range ? new GridRange(range.Start.Row, range.Start.Column, range.End.Row, range.End.Column) : null;
        return new WorkbookSheetView(
            sheet.Name,
            sheet.Kind,
            sheet.Visibility,
            used is { } cells ? WorkbookRange.AddressText(cells) : null,
            used is { } r ? r.LastRow - r.FirstRow + 1 : 0,
            used is { } c ? c.LastColumn - c.FirstColumn + 1 : 0,
            [.. sheet.ReadCharts().Select(static chart => new WorkbookChartView(
                chart.Info.Index, chart.Info.Name, chart.Info.ChartKind, chart.AnchorRange is { } anchor ? WorkbookRange.AddressText(anchor) : null))]);
    }
}
