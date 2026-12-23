// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance;

/// <summary>
/// The table edits against PowerPoint (spec 13, TR-TBL-004, TR-TBL-003): the decks of <c>corpus/tables/editing</c> hold each table before a command of
/// PowerPoint and after it; the same edit of PowerSharp gives the same grid, the same merged areas, the same texts and the same effective fills. An insert of
/// PowerPoint copies the row below or the column after. PowerPoint also keeps the width of the table when it inserts a column, by scaling every column, the
/// new one included, while <c>InsertColumns</c> widens the table (FR-TBL-103); the grid widths of that command are compared after the same scaling.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TBL-004")]
public sealed class TableEditingConformanceTests
{
    [TestMethod]
    [DataRow(1, "insertRow")]
    [DataRow(2, "insertColumn")]
    [DataRow(3, "deleteRow")]
    [DataRow(4, "deleteColumn")]
    [DataRow(5, "mergeBlock")]
    [DataRow(6, "mergeRow")]
    [DataRow(7, "splitCell")]
    [DataRow(8, "splitMerged")]
    public void TheEdit_GivesWhatPowerPointGives(int slide, string command)
    {
        using Presentation before = Load("table-editing-before");
        using Presentation after = Load("table-editing-after");
        Table table = before.Slides[slide - 1].Shapes.Shapes.OfType<Table>().Single();
        Table expected = after.Slides[slide - 1].Shapes.Shapes.OfType<Table>().Single();
        Assert.AreEqual(command, table.Name);

        long width = table.Columns.Sum(static column => column.Width.Emu);
        Edit(table, command);
        double scale = command == "insertColumn" ? width / (double)table.Columns.Sum(static column => column.Width.Emu) : 1;

        Assert.AreEqual(Describe(expected, 1), Describe(table, scale));
    }

    private static void Edit(Table table, string command)
    {
        switch (command)
        {
            case "insertRow":
                _ = table.InsertRows(2, 1, Tables.FormatSource.After);
                break;
            case "insertColumn":
                _ = table.InsertColumns(2, 1, Tables.FormatSource.After);
                break;
            case "deleteRow":
                table.DeleteRows(1, 1);
                break;
            case "deleteColumn":
                table.DeleteColumns(1, 1);
                break;
            case "mergeBlock":
                _ = table.MergeCells(new TableRange(0, 0, 2, 2));
                break;
            case "mergeRow":
                _ = table.MergeCells(new TableRange(1, 0, 1, 3));
                break;
            case "splitCell":
                _ = table.SplitCell(1, 1, 2, 1);
                break;
            default:
                _ = table.SplitCell(0, 0, 2, 1);
                break;
        }
    }

    private static Presentation Load(string feature)
    {
        CorpusFile? file = CorpusApi.Query("feature:" + feature).FirstOrDefault(static file => file.IsCached);
        if (file is null)
        {
            Assert.Inconclusive($"The corpus cache has no file with the tag feature:{feature}; fetch it from the corpus store.");
        }

        using var stream = new MemoryStream(file!.ReadAllBytes());
        return Presentation.Load(stream);
    }

    // Widths and heights in EMU, then for each cell its spans, its place in a merged area, its text and the fill that it shows.
    private static string Describe(Table table, double scale)
    {
        var text = new StringBuilder();
        _ = text.Append("columns ").Append(string.Join(' ', table.Columns.Select(column => Math.Round(column.Width.Emu * scale, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture))));
        for (int r = 0; r < table.Rows.Count; r++)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"\nrow {table.Rows[r].Height.Emu}");
            for (int c = 0; c < table.Columns.Count; c++)
            {
                TableCell cell = table[r, c];
                string words = string.Join('|', (cell.TextBody?.Paragraphs ?? []).Select(static paragraph => string.Concat(paragraph.Runs.Select(static run => run.Text))));
                _ = text.Append(CultureInfo.InvariantCulture, $"\n  {r},{c} {cell.RowSpan}x{cell.ColumnSpan} {cell.IsHorizontalContinuation} {cell.IsVerticalContinuation} '{words}' {table.GetEffectiveCellFormat(r, c).Fill.Value}");
            }
        }

        return text.ToString();
    }
}
