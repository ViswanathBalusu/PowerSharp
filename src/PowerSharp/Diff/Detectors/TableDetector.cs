// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Diffing;

/// <summary>Compares row and column counts, cell text, merges and the style of two matched tables.</summary>
internal sealed class TableDetector : IChangeDetector<Table>
{
    public void Detect(Table before, Table after, DiffOptions options, ICollection<DiffChange> changes)
    {
        var sink = new ChangeSink(changes, DiffElementKind.Table, ElementRef.Of(before), ElementRef.Of(after));
        sink.Number("rowCount", before.Rows.Count, after.Rows.Count);
        sink.Number("columnCount", before.Columns.Count, after.Columns.Count);
        if (options.IncludeFormatting)
        {
            sink.Add(!Equals(before.Style, after.Style), "style", before.Style?.ToString(), after.Style?.ToString());
        }

        // Cells are compared by their place; rows and columns that only one side has show in the counts.
        for (int row = 0; row < Math.Min(before.Rows.Count, after.Rows.Count); row++)
        {
            for (int column = 0; column < Math.Min(before.Columns.Count, after.Columns.Count); column++)
            {
                TableCell was = before[row, column];
                TableCell now = after[row, column];
                string cell = string.Create(CultureInfo.InvariantCulture, $"rows[{row}].cells[{column}]");
                sink.Content(cell + ".text", TextOf(was.TextBody), TextOf(now.TextBody), options);
                sink.Text(cell + ".merge", Merge(was), Merge(now));
            }
        }
    }

    internal static string TextOf(TextBody? body)
    {
        return body is null ? string.Empty : string.Join('\n', body.Paragraphs.Select(static paragraph => paragraph.Text));
    }

    private static string Merge(TableCell cell)
    {
        return cell.IsMergeOrigin ? string.Create(CultureInfo.InvariantCulture, $"{cell.RowSpan}x{cell.ColumnSpan}") : string.Empty;
    }
}
