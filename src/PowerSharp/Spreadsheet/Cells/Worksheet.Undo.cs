// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Spreadsheet;

/// <summary>The content of a worksheet at one moment.</summary>
/// <param name="Worksheet">The worksheet.</param>
/// <param name="Name">Its name.</param>
/// <param name="Content">What it held, or <see langword="null"/> when it was not read yet.</param>
internal sealed record WorksheetState(Worksheet Worksheet, string Name, WorksheetContent? Content);

/// <summary>The cells and properties of a worksheet at one moment.</summary>
internal sealed class WorksheetContent
{
    internal required Dictionary<long, CellRecord> Cells { get; init; }

    internal required SpreadsheetTable[] Tables { get; init; }

    internal required int[] HiddenRows { get; init; }

    internal required int[] HiddenColumns { get; init; }

    internal required KeyValuePair<int, int>[] RowStyles { get; init; }

    internal required ColumnStyleSpan[] ColumnStyles { get; init; }

    internal required GridRange[] MergedRanges { get; init; }
}

public sealed partial class Worksheet
{
    internal WorksheetState CaptureState()
    {
        WorksheetContent? content = IsPending || _loadFailure is not null
            ? null
            : new WorksheetContent
            {
                Cells = _store.CopyRecords(),
                Tables = [.. _tables],
                HiddenRows = [.. _hiddenRows],
                HiddenColumns = [.. _hiddenColumns],
                RowStyles = [.. _rowStyles],
                ColumnStyles = [.. _columnStyles],
                MergedRanges = [.. _mergedRanges],
            };
        return new WorksheetState(this, _name, content);
    }

    internal void RestoreState(WorksheetState state)
    {
        _name = state.Name;
        if (state.Content is null && (IsPending || _loadFailure is not null))
        {
            return;
        }

        WorksheetContent? content = state.Content;
        _store.SetRecords(content?.Cells);
        Replace(_tables, content?.Tables);
        Replace(_columnStyles, content?.ColumnStyles);
        Replace(_mergedRanges, content?.MergedRanges);
        _hiddenRows.Clear();
        _hiddenRows.UnionWith(content?.HiddenRows ?? []);
        _hiddenColumns.Clear();
        _hiddenColumns.UnionWith(content?.HiddenColumns ?? []);
        _rowStyles.Clear();
        foreach (KeyValuePair<int, int> style in content?.RowStyles ?? [])
        {
            _rowStyles[style.Key] = style.Value;
        }

        if (content is null)
        {
            // It was read after the state was taken: the next access reads it again.
            MarkPending(Workbook.Source!, Workbook.Source!.FindWorksheet(Index)!);
        }

        static void Replace<T>(List<T> list, T[]? items)
        {
            list.Clear();
            list.AddRange(items ?? []);
        }
    }
}
