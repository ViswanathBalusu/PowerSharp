// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>Tables for the tests of the structural edits, and a description of a table that shows its whole state.</summary>
internal static class TableEditFixtures
{
    /// <summary>A table on a slide whose cell (r, c) holds the text "r,c"; column c is 1000 + c wide, row r is 500 + r high.</summary>
    internal static Table Add(Presentation presentation, int rows, int columns)
    {
        var widths = new Length[columns];
        var heights = new Length[rows];
        for (int c = 0; c < columns; c++)
        {
            widths[c] = new Length(1000 + c);
        }

        for (int r = 0; r < rows; r++)
        {
            heights[r] = new Length(500 + r);
        }

        var table = new Table(widths, heights);
        AddSlide(presentation).Shapes.Shapes.Add(table);
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                _ = table[r, c].EnsureTextBody().Paragraphs[0].AppendRun(r.ToString(CultureInfo.InvariantCulture) + "," + c.ToString(CultureInfo.InvariantCulture));
            }
        }

        return table;
    }

    internal static void Merge(Table table, int row, int column, int rowSpan, int columnSpan)
    {
        MergeMap.SetArea(table, new TableRange(row, column, rowSpan, columnSpan));
    }

    internal static string CellText(TableCell cell)
    {
        var text = new StringBuilder();
        foreach (Paragraph paragraph in cell.TextBody?.Paragraphs ?? [])
        {
            if (text.Length > 0)
            {
                _ = text.Append('|');
            }

            foreach (Run run in paragraph.Runs)
            {
                _ = text.Append(run.Text);
            }
        }

        return text.ToString();
    }

    /// <summary>Widths, heights, identifiers, and for every cell its spans, flags, text and fill.</summary>
    internal static string Describe(Table table)
    {
        var text = new StringBuilder();
        foreach (TableColumn column in table.Columns)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"[{column.Width.Emu} {column.ColumnId}]");
        }

        foreach (TableRow row in table.Rows)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"\n{row.Height.Emu} {row.RowId}:");
            foreach (TableCell cell in row.Cells)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $" ({cell.RowSpan}x{cell.ColumnSpan} {cell.IsHorizontalContinuation} {cell.IsVerticalContinuation} '{CellText(cell)}' {cell.Format.Fill})");
            }
        }

        return text.ToString();
    }

    /// <summary>The grid invariants of section 3.2: a cell per column, positions that match, and consistent merged areas.</summary>
    internal static void AssertInvariants(Table table)
    {
        for (int r = 0; r < table.Rows.Count; r++)
        {
            Assert.HasCount(table.Columns.Count, table.Rows[r].Cells);
            Assert.AreEqual(r, table.Rows[r].Index);
            for (int c = 0; c < table.Columns.Count; c++)
            {
                Assert.AreEqual(r, table[r, c].RowIndex);
                Assert.AreEqual(c, table[r, c].ColumnIndex);
            }
        }

        for (int c = 0; c < table.Columns.Count; c++)
        {
            Assert.AreEqual(c, table.Columns[c].Index);
        }

        var map = MergeMap.Build(table);
        Assert.IsTrue(map.IsConsistent, Describe(table));
    }

    /// <summary>Runs one edit, checks that it is one version step and one undo step, and that undo and redo give the two states again.</summary>
    internal static void AssertOneStep(Presentation presentation, Table table, Action edit)
    {
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        string before = Describe(table);
        long version = presentation.Version;
        edit();
        string after = Describe(table);
        Assert.AreEqual(version + 1, presentation.Version, "one version step");
        Assert.HasCount(1, history.ChangeSets);
        AssertInvariants(table);
        Assert.IsNotNull(history.Undo());
        Assert.AreEqual(before, Describe(table));
        AssertInvariants(table);
        Assert.IsNotNull(history.Redo());
        Assert.AreEqual(after, Describe(table));
    }
}
