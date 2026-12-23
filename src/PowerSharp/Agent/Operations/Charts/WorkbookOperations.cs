// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>Writes cells of the workbook of a chart, after which the chart shows them (spec 16 section 12.3).</summary>
public sealed record SetWorkbookCellsOperation() : DeckOperation("setWorkbookCells")
{
    /// <summary>Gets the ref of the chart, its workbook or a sheet.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the first cell, such as <c>Sheet1!B2</c>.</summary>
    public required string Anchor { get; init; }

    /// <summary>Gets the rows of values: numbers, texts, booleans, <see langword="null"/>, <c>{"formula": ...}</c> or <c>{"date": ...}</c>.</summary>
    public required IReadOnlyList<IReadOnlyList<JsonElement>> Values { get; init; }

    /// <summary>Gets the number format of the written cells.</summary>
    public string? NumberFormat { get; init; }

    /// <summary>Gets a value indicating whether formulas are computed after the write; <see langword="true"/> when left out.</summary>
    public bool? Recalculate { get; init; }

    /// <summary>Gets a value indicating whether a chart without a workbook gets one.</summary>
    public bool CreateWorkbook { get; init; }
}

/// <summary>Turns the series into the categories and back (spec 16 section 12.3).</summary>
public sealed record SwitchRowColumnOperation() : DeckOperation("switchRowColumn")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }
}

internal static class WorkbookOperations
{
    private const int MaxCells = 100_000;

    public static void Validate(SetWorkbookCellsOperation operation, ValidationContext context)
    {
        string target = ChartTarget(operation.Target);
        if (TryPath(context, target) is { } path && Is<Chart>(context, path, operation.Target, "a chart, its workbook or a sheet"))
        {
            _ = Trial(context, path, operation.Target, (chart, _, fault) => Write(operation, chart, fault));
        }
    }

    public static void Apply(SetWorkbookCellsOperation operation, ApplyContext context)
    {
        _ = Run(context, ChartTarget(operation.Target), (chart, _, fault) => Write(operation, chart, fault));
    }

    public static void Validate(SwitchRowColumnOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path && Is<Chart>(context, path, operation.Target, "a chart"))
        {
            _ = Trial(context, path, operation.Target, static (chart, _, fault) => Switch(chart, fault));
        }
    }

    public static void Apply(SwitchRowColumnOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, static (chart, _, fault) => Switch(chart, fault));
    }

    // A workbook or sheet ref names the chart before its workbook step.
    private static string ChartTarget(string target)
    {
        int at = target.IndexOf("/workbook", StringComparison.Ordinal);
        return at < 0 ? target : target[..at];
    }

    private static void Switch(Chart chart, ChartFault fault)
    {
        try
        {
            chart.Data.SwitchRowColumn();
        }
        catch (InvalidOperationException exception)
        {
            fault(ChartErrorCodes.DataShapeInvalid, "/target", exception.Message, "references that form one rectangle");
        }
    }

    private static void Write(SetWorkbookCellsOperation operation, Chart chart, ChartFault fault)
    {
        long count = 0;
        foreach (IReadOnlyList<JsonElement> row in operation.Values)
        {
            count += row.Count;
        }

        if (count is 0 or > MaxCells)
        {
            fault(count == 0 ? ChartErrorCodes.DataShapeInvalid : ChartErrorCodes.LimitExceeded, "/values", "Give 1 to 100000 values.", "1 to 100000 values", Say($"{count}"));
            return;
        }

        if (chart.Data.SourceKind == ChartDataSourceKind.None && !operation.CreateWorkbook)
        {
            fault(ChartErrorCodes.NoWorkbook, "/target", "The chart has no workbook.", "createWorkbook true");
            return;
        }

        ChartData.EditCells(chart, workbook => Fill(operation, workbook, fault), operation.Recalculate ?? true);
    }

    private static void Fill(SetWorkbookCellsOperation operation, ChartWorkbook workbook, ChartFault fault)
    {
        Cell first = workbook.GetCell(operation.Anchor);
        for (int r = 0; r < operation.Values.Count; r++)
        {
            for (int c = 0; c < operation.Values[r].Count; c++)
            {
                string pointer = Say($"/values/{r}/{c}");
                if (first.Row + r >= SpreadsheetGrid.MaxRows || first.Column + c >= SpreadsheetGrid.MaxColumns)
                {
                    fault(ChartErrorCodes.InvalidCellReference, pointer, "The value lies outside the grid of a worksheet.");
                    return;
                }

                Cell cell = first.Worksheet[first.Row + r, first.Column + c];
                if (!Set(cell, operation.Values[r][c]))
                {
                    fault(ChartErrorCodes.DataShapeInvalid, pointer, "A value is a number, a text, a boolean, null, a formula or a date.", "a cell value", operation.Values[r][c].ToString());
                    return;
                }

                if (operation.NumberFormat is { } format)
                {
                    cell.SetNumberFormat(format);
                }
            }
        }
    }

    private static bool Set(Cell cell, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                cell.SetValue(value.GetDouble());
                return true;
            case JsonValueKind.String:
                cell.SetValue(value.GetString()!);
                return true;
            case JsonValueKind.True or JsonValueKind.False:
                cell.SetValue(value.GetBoolean());
                return true;
            case JsonValueKind.Null:
                cell.SetValue((string?)null!);
                return true;
            case JsonValueKind.Object when value.TryGetProperty("formula", out JsonElement formula) && formula.ValueKind == JsonValueKind.String:
                string text = formula.GetString()!;
                cell.SetFormula(text.StartsWith('=') ? text[1..] : text);
                return true;
            case JsonValueKind.Object when value.TryGetProperty("date", out JsonElement date) && date.ValueKind == JsonValueKind.String
                && DateTime.TryParse(date.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out DateTime moment):
                cell.SetValue(moment);
                return true;
            default:
                return false;
        }
    }
}
