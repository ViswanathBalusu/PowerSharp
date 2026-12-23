// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet;

/// <summary>The content of a workbook at one moment. The data edits of a chart keep one, so that a rollback and an undo put the workbook back together with the chart (spec 16 FR-CHM-261).</summary>
internal sealed class WorkbookState
{
    internal required WorksheetState[] Worksheets { get; init; }

    internal required DefinedName[] DefinedNames { get; init; }

    internal required DateSystem DateSystem { get; init; }

    internal required WorkbookChanges? Changes { get; init; }

    internal required bool HasDirtyCells { get; init; }
}

public sealed partial class ChartWorkbook
{
    /// <summary>Copies what the edits of the workbook change. A worksheet that is still in the package is not read for it.</summary>
    /// <returns>The state.</returns>
    internal WorkbookState CaptureState()
    {
        var sheets = new WorksheetState[_worksheets.Count];
        for (int i = 0; i < sheets.Length; i++)
        {
            sheets[i] = _worksheets[i].CaptureState();
        }

        return new WorkbookState
        {
            Worksheets = sheets,
            DefinedNames = [.. _definedNames],
            DateSystem = _dateSystem,
            Changes = Source?.Changes?.Capture(),
            HasDirtyCells = Calculation.Dirty.HasMarks,
        };
    }

    /// <summary>Puts the workbook back to a state of its own. No listener hears of it.</summary>
    /// <param name="state">The state.</param>
    internal void RestoreState(WorkbookState state)
    {
        List<Worksheet> sheets = [];
        foreach (WorksheetState sheet in state.Worksheets)
        {
            sheet.Worksheet.RestoreState(sheet);
            sheets.Add(sheet.Worksheet);
        }

        _worksheets.Clear();
        _worksheets.AddRange(sheets);
        _definedNames.Clear();
        _definedNames.AddRange(state.DefinedNames);
        _dateSystem = state.DateSystem;
        if (state.Changes is { } changes)
        {
            Source!.Changes!.Restore(changes);
        }

        Calculation.Graph.Invalidate();
        Calculation.Dirty.ClearAll();
        if (state.HasDirtyCells)
        {
            Calculation.Dirty.MarkAllDirty();
        }
    }
}
