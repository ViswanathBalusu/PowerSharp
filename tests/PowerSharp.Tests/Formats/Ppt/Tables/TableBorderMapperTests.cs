// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tables;
using PowerSharp.Testing;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Tables;

/// <summary>Merged cells and the borders of table groups (T22.17.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TableBorderMapperTests
{
    private const int Red = 0x000000FF;
    private const int Blue = 0x00FF0000;

    [TestMethod]
    [Requirement("FR-PPT-301")]
    public void CellsOverSeveralColumnsAndRows_AreMerged()
    {
        Table table = TableRecords.Read(TableRecords.Group(
            300,
            200,
            [100, 100],
            TableRecords.Cell(3001, 0, 0, 200, 100),
            TableRecords.Cell(3002, 200, 0, 300, 200),
            TableRecords.Cell(3003, 0, 100, 100, 200),
            TableRecords.Cell(3004, 100, 100, 200, 200)));

        Assert.AreEqual(new TableRange(0, 0, 1, 2), table.GetMergeArea(0, 1));
        Assert.AreEqual(new TableRange(0, 2, 2, 1), table.GetMergeArea(1, 2));
        Assert.IsNull(table.GetMergeArea(1, 0));
    }

    [TestMethod]
    [Requirement("FR-PPT-301")]
    public void Lines_GiveBothCellsBesideThemTheirBorder()
    {
        Table table = TableRecords.Read(TableRecords.Group(
            200,
            200,
            [100, 100],
            [
                .. TableRecords.Grid([100, 100], [100, 100]),
                TableRecords.Line(3010, 100, 0, 100, 200, Red, 25400),
                TableRecords.Line(3011, 0, 100, 100, 100, Blue),
                TableRecords.Line(3012, 0, 0, 0, 200, Blue, 38100),
            ]));

        foreach (int row in (int[])[0, 1])
        {
            AssertLine(table[row, 0].Format.BorderRight, 255, 0, 0, 25400);
            AssertLine(table[row, 1].Format.BorderLeft, 255, 0, 0, 25400);
            AssertLine(table[row, 0].Format.BorderLeft, 0, 0, 255, 38100);
            Assert.IsNull(table[row, 1].Format.BorderRight);
        }

        AssertLine(table[0, 0].Format.BorderBottom, 0, 0, 255, 12700);
        AssertLine(table[1, 0].Format.BorderTop, 0, 0, 255, 12700);
        Assert.IsNull(table[0, 1].Format.BorderBottom);
        Assert.IsNull(table[0, 0].Format.BorderTop);
    }

    [TestMethod]
    [Requirement("FR-PPT-301")]
    public void LinesAcrossACell_AreItsDiagonals()
    {
        Table table = TableRecords.Read(TableRecords.Group(
            200,
            100,
            [100],
            [
                .. TableRecords.Grid([100, 100], [100]),
                TableRecords.Line(3010, 0, 0, 100, 100, Red),
                TableRecords.Line(3011, 100, 0, 200, 100, Blue, 12700, F.FlipVFlag),
            ]));

        AssertLine(table[0, 0].Format.BorderDiagonalDown, 255, 0, 0, 12700);
        Assert.IsNull(table[0, 0].Format.BorderDiagonalUp);
        AssertLine(table[0, 1].Format.BorderDiagonalUp, 0, 0, 255, 12700);
        Assert.IsNull(table[0, 1].Format.BorderDiagonalDown);
    }

    private static void AssertLine(LineProperties? line, byte red, byte green, byte blue, long width)
    {
        Assert.IsNotNull(line);
        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(red, green, blue)), line.Fill);
        Assert.AreEqual(width, line.Width!.Value.Emu);
    }
}
