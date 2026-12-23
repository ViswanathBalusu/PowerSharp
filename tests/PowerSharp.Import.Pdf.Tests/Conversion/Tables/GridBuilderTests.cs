// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Tables;
using PowerSharp.Import.Pdf.Tests.Conversion.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Tables;

[TestClass]
[Requirement("FR-IMP-330")]
[Requirement("FR-IMP-331")]
public sealed class GridBuilderTests
{
    [TestMethod]
    public void ARegularGrid_HasACellForEachRectangle()
    {
        using TextPage page = new TextPage().Grid();

        DetectedGrid grid = page.Grids().Single();

        AssertPlaces([100, 200, 300, 400], grid.Columns);
        AssertPlaces([100, 120, 140, 160], grid.Rows);
        Assert.AreEqual(9, grid.Cells.Count);
        Assert.IsTrue(grid.Cells.All(static cell => cell is { RowSpan: 1, ColumnSpan: 1 }));
        Assert.HasCount(8, grid.Segments);
    }

    [TestMethod]
    public void CellsThatAreDrawnAsRectangles_AreAGrid()
    {
        using var page = new TextPage();
        for (int i = 0; i < 6; i++)
        {
            _ = page.Raw(TextPage.Invariant($"{100 + (100 * (i % 3))} {600 - (20 * (i / 3))} 100 20 re S"));
        }

        Assert.AreEqual(6, page.Grids().Single().Cells.Count);
    }

    [TestMethod]
    public void MissingLines_MergeCells()
    {
        // Three columns and rows: the first two cells of the first row and the last two of the last column are one.
        using TextPage page = new TextPage()
            .Line(100, 100, 400, 100).Line(100, 120, 400, 120).Line(100, 140, 300, 140).Line(100, 160, 400, 160)
            .Line(100, 100, 100, 160).Line(200, 120, 200, 160).Line(300, 100, 300, 160).Line(400, 100, 400, 160);

        DetectedGrid grid = page.Grids().Single();

        Assert.AreEqual("0,0 1x2|0,2 1x1|1,0 1x1|1,1 1x1|1,2 2x1|2,0 1x1|2,1 1x1", string.Join('|', grid.Cells.Select(static cell => $"{cell.Row},{cell.Column} {cell.RowSpan}x{cell.ColumnSpan}")));
        Assert.AreEqual(grid.CellIndex[1, 2], grid.CellIndex[2, 2]);
    }

    [TestMethod]
    [DataRow(11.0, 9)]
    [DataRow(9.0, 8)]
    public void ALineAlongHalfOfASide_SeparatesCells(double length, int cells)
    {
        // The line between the last two cells of the first column of lines is only a part of their side of 20 points.
        using TextPage page = new TextPage()
            .Line(100, 100, 400, 100).Line(100, 120, 400, 120).Line(100, 140, 400, 140).Line(100, 160, 400, 160)
            .Line(100, 100, 100, 160).Line(200, 100, 200, 160).Line(300, 100, 300, 140 + length).Line(400, 100, 400, 160);

        Assert.AreEqual(cells, page.Grids().Single().Cells.Count);
    }

    [TestMethod]
    public void AreasThatAreNoRectangle_AreNoGrid()
    {
        // The missing sides join three rectangles in the form of an L.
        using TextPage page = new TextPage()
            .Line(100, 100, 300, 100).Line(200, 120, 300, 120).Line(100, 140, 300, 140)
            .Line(100, 100, 100, 140).Line(200, 100, 200, 120).Line(300, 100, 300, 140);

        Assert.IsEmpty(page.Grids());
    }

    [TestMethod]
    [DataRow(2, 5)]
    [DataRow(5, 2)]
    public void TwoLinesInOneDirection_AreNoGrid(int horizontal, int vertical)
    {
        using var page = new TextPage();
        for (int i = 0; i < horizontal; i++)
        {
            _ = page.Line(100, 100 + (20 * i), 100 + (50 * (vertical - 1)), 100 + (20 * i));
        }

        for (int i = 0; i < vertical; i++)
        {
            _ = page.Line(100 + (50 * i), 100, 100 + (50 * i), 100 + (20 * (horizontal - 1)));
        }

        Assert.IsEmpty(page.Grids());
    }

    [TestMethod]
    public void ALineThatLeavesTheGrid_IsNotLost()
    {
        using TextPage page = new TextPage().Grid().Line(100, 120, 500, 120);

        Assert.IsEmpty(page.Grids());
    }

    [TestMethod]
    public void DoubleLines_AreOneLineOfTheGrid()
    {
        using TextPage page = new TextPage().Grid(0.5).Line(100, 121.5, 400, 121.5, 0.5);

        DetectedGrid grid = page.Grids().Single();

        AssertPlaces([100, 120.75, 140, 160], grid.Rows);
        Assert.IsTrue(grid.Horizontal[1, 0]!.IsDouble);
        Assert.AreEqual(2, grid.Horizontal[1, 0]!.Thickness, 1e-3);
        Assert.IsFalse(grid.Horizontal[0, 0]!.IsDouble);
    }

    [TestMethod]
    public void TwoGrids_AreSeparate()
    {
        using TextPage page = new TextPage().Grid().Raw("1 0 0 1 0 -100 cm").Grid();

        Assert.AreEqual("100 200", string.Join(' ', page.Grids().Select(static grid => TextPage.Invariant($"{grid.Rows[0]:0}"))));
    }

    [TestMethod]
    [Requirement("FR-IMP-332")]
    public void TooManyCells_AreNoGridAndReported()
    {
        using TextPage page = new TextPage().Grid();

        Assert.IsEmpty(page.Grids(maxCells: 8));
        Assert.HasCount(1, page.Grids(maxCells: 9));
        Assert.IsGreaterThan(0, page.Document.Count("PS3119"));
    }

    [TestMethod]
    public void TooManyComparisons_GiveNoGrid()
    {
        using TextPage page = new TextPage().Grid();

        Assert.IsEmpty(page.Grids(budget: 20));
    }

    private static void AssertPlaces(double[] expected, double[] actual)
    {
        Assert.HasCount(expected.Length, actual);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], actual[i], 1e-3);
        }
    }
}
