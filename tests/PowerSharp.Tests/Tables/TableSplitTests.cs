// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>Splitting cells by counts (FR-TBL-026). The expected grids are those that PowerPoint 16.0 build 20625 wrote for the same splits.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-026")]
public sealed class TableSplitTests
{
    [TestMethod]
    public void SplitCell_SingleCell_Into3By2()
    {
        using Presentation presentation = NewPresentation();
        Table table = Sized(presentation, [2_540_000, 2_540_000, 2_540_000], 3);
        _ = table[1, 1].TextBody!.Paragraphs[0].AppendRun("X");
        table[1, 1].TextBody!.Paragraphs[0].EndProperties.Size = Length.FromPoints(24);
        table[1, 1].Format.Fill = new SolidFill(ColorSpec.FromSrgb(0x66, 0x33, 0xFF));
        LineProperties top = Line(1);
        LineProperties right = Line(2);
        table[1, 1].Format.BorderTop = top;
        table[1, 1].Format.BorderRight = right;

        System.Collections.Generic.IReadOnlyList<TableCell> cells = [];
        AssertOneStep(presentation, table, () => cells = table.SplitCell(1, 1, 3, 2));

        CollectionAssert.AreEqual(new long[] { 2_540_000, 846_667, 846_666, 846_667, 2_540_000 }, table.Columns.Select(static c => c.Width.Emu).ToArray());
        CollectionAssert.AreEqual(new long[] { 508_000, 254_000, 254_000, 508_000 }, table.Rows.Select(static r => r.Height.Emu).ToArray());
        Assert.HasCount(6, cells);
        Assert.AreSame(table[1, 1], cells[0]);
        Assert.AreSame(table[2, 3], cells[5]);
        Assert.AreEqual((1, 3), (table[0, 1].RowSpan, table[0, 1].ColumnSpan));
        Assert.AreEqual((2, 1), (table[1, 0].RowSpan, table[1, 0].ColumnSpan));
        Assert.AreEqual("X", CellText(cells[0]));
        Assert.AreEqual("", CellText(cells[4]));
        Assert.AreEqual(Length.FromPoints(24), cells[4].TextBody!.Paragraphs[0].EndProperties.Size);
        Assert.AreEqual(table[1, 1].Format.Fill, cells[5].Format.Fill);

        // Edges inside the former cell take its right border on both sides; its bottom border was not set.
        Assert.IsNull(cells[0].Format.BorderLeft);
        Assert.AreEqual(right, cells[1].Format.BorderLeft);
        Assert.AreEqual(right, cells[1].Format.BorderRight);
        Assert.AreEqual(top, cells[2].Format.BorderTop);
        Assert.IsNull(cells[3].Format.BorderTop);
        Assert.AreEqual(right, cells[3].Format.BorderRight);
    }

    [TestMethod]
    public void SplitCell_MergedArea4By2_Into2By2_UsesTheGrid()
    {
        using Presentation presentation = NewPresentation();
        Table table = Sized(presentation, [1_524_000, 1_524_000, 1_524_000, 1_524_000, 1_524_000], 3);
        _ = table.MergeCells(new TableRange(0, 0, 2, 4), new MergeOptions { Text = MergeTextMode.KeepOrigin });

        AssertOneStep(presentation, table, () => Assert.HasCount(4, table.SplitCell(0, 0, 2, 2)));

        Assert.HasCount(5, table.Columns);
        Assert.HasCount(3, table.Rows);
        Assert.AreEqual(new TableRange(0, 2, 1, 2), table.GetMergeArea(0, 3));
        Assert.AreEqual(new TableRange(1, 0, 1, 2), table.GetMergeArea(1, 1));
    }

    // Columns of 60, 100, 240 and 100 pt: three merged ones split in two give 200 pt each, not two and one columns.
    [TestMethod]
    public void SplitCell_UnevenArea_SplitsByWidth()
    {
        using Presentation presentation = NewPresentation();
        Table table = Sized(presentation, [762_000, 1_270_000, 3_048_000, 1_270_000], 2);
        _ = table.MergeCells(new TableRange(0, 0, 1, 3));

        _ = table.SplitCell(0, 0, 2, 1);

        CollectionAssert.AreEqual(new long[] { 762_000, 1_270_000, 508_000, 2_540_000, 1_270_000 }, table.Columns.Select(static c => c.Width.Emu).ToArray());
        Assert.AreEqual(new TableRange(0, 0, 1, 3), table.GetMergeArea(0, 0));
        Assert.IsNull(table.GetMergeArea(0, 3));
        Assert.AreEqual(new TableRange(1, 2, 1, 2), table.GetMergeArea(1, 3));
        AssertInvariants(table);
    }

    // Two merged columns split in three: the old grid line stays for the other row.
    [TestMethod]
    public void SplitCell_MergedArea2_Into3_InsertsLines()
    {
        using Presentation presentation = NewPresentation();
        Table table = Sized(presentation, [2_540_000, 2_540_000, 2_540_000], 2);
        _ = table.MergeCells(new TableRange(0, 0, 1, 2));

        AssertOneStep(presentation, table, () => Assert.HasCount(3, table.SplitCell(0, 1, 3, 1)));

        CollectionAssert.AreEqual(new long[] { 1_693_333, 846_667, 846_667, 1_693_333, 2_540_000 }, table.Columns.Select(static c => c.Width.Emu).ToArray());
        Assert.AreEqual(new TableRange(0, 1, 1, 2), table.GetMergeArea(0, 2));
        Assert.AreEqual(new TableRange(1, 0, 1, 2), table.GetMergeArea(1, 0));
        Assert.AreEqual(new TableRange(1, 2, 1, 2), table.GetMergeArea(1, 3));
    }

    // Three merged rows of 40 pt split in two: 60 pt each.
    [TestMethod]
    public void SplitCell_Rows_InsertsALine()
    {
        using Presentation presentation = NewPresentation();
        Table table = Sized(presentation, [3_810_000, 3_810_000], 4);
        _ = table.MergeCells(new TableRange(0, 0, 3, 1));

        _ = table.SplitCell(0, 0, 1, 2);

        CollectionAssert.AreEqual(new long[] { 508_000, 254_000, 254_000, 508_000, 508_000 }, table.Rows.Select(static r => r.Height.Emu).ToArray());
        Assert.AreEqual(new TableRange(0, 0, 2, 1), table.GetMergeArea(1, 0));
        Assert.AreEqual(new TableRange(2, 0, 2, 1), table.GetMergeArea(3, 0));
        Assert.AreEqual(new TableRange(1, 1, 2, 1), table.GetMergeArea(2, 1));
        AssertInvariants(table);
    }

    [TestMethod]
    public void SplitCell_OneByOne_ChangesNothing()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 2);
        long version = presentation.Version;

        Assert.AreSame(table[0, 0], table.SplitCell(0, 0, 1, 1).Single());

        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void SplitCell_InvalidCounts_Throw()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 2);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.SplitCell(0, 0, 0, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.SplitCell(0, 0, 1000, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.SplitCell(2, 0, 2, 1));
    }

    [TestMethod]
    public void SplitCell_BeyondTheColumnLimit_Throws()
    {
        using Presentation presentation = NewPresentation();
        Table table = Sized(presentation, [914_400_000], 1);

        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(() => table.SplitCell(0, 0, 1001, 1));

        StringAssert.Contains(error.Message, "MaxTableColumns", StringComparison.Ordinal);
        Assert.HasCount(1, table.Columns);
    }

    internal static LineProperties Line(long width)
    {
        return LineProperties.Solid(ColorSpec.FromSrgb(0, 0, 0), new Length(width * 12_700));
    }

    internal static Table Sized(Presentation presentation, long[] widths, int rows)
    {
        Table table = new([.. widths.Select(static w => new Length(w))], [.. Enumerable.Repeat(new Length(508_000), rows)]);
        AddSlide(presentation).Shapes.Shapes.Add(table);
        foreach (TableRow row in table.Rows)
        {
            foreach (TableCell cell in row.Cells)
            {
                _ = cell.EnsureTextBody();
            }
        }

        return table;
    }
}
