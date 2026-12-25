// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.Effective.TableStyleFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables.Effective;

/// <summary>The border rules of spec 13 section 6.4.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-083")]
[Requirement("FR-TBL-086")]
public sealed class BorderResolverTests
{
    [TestMethod]
    public void OuterAndInsideEdges_AndDiagonals_ComeFromTheStyle()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 3, 3);
        style[TableRegion.WholeTable] = Part(Borders(10));

        EffectiveCellFormat corner = table.GetEffectiveCellFormat(0, 0);
        EffectiveCellFormat last = table.GetEffectiveCellFormat(2, 2);

        AssertEdges(corner, 10, 15, 12, 14);
        AssertEdges(last, 15, 11, 14, 13);
        Assert.AreEqual((byte?)16, Gray(corner.BorderDiagonalDown));
        Assert.AreEqual((byte?)17, Gray(corner.BorderDiagonalUp));
    }

    [TestMethod]
    public void RegionBoundaries_AreRelativeToTheRegion()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 3, 3, new TableOptions { FirstRow = true, FirstColumn = true });
        style[TableRegion.FirstColumn] = Part(Borders(30));
        style[TableRegion.FirstRow] = Part(Borders(20));

        // The first row is one row high: top and bottom are its boundary, left and right only at the table sides.
        AssertEdges(table.GetEffectiveCellFormat(0, 1), 25, 25, 22, 23);

        // The first column is one column wide: left and right are its boundary, top and bottom only at the table sides.
        AssertEdges(table.GetEffectiveCellFormat(1, 0), 30, 31, 23, 34);
    }

    [TestMethod]
    public void SharedEdge_DirectOfAboveOnly_ElseHigherRegion_ElseBelow()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 3, 3, new TableOptions { FirstRow = true, BandedRows = true });
        style[TableRegion.FirstRow] = Part(Borders(20));
        style[TableRegion.Band1Horizontal] = Part(Borders(40));
        style[TableRegion.Band2Horizontal] = Part(Borders(50));

        // Row 0 (FirstRow) over row 1 (band 1): the first row wins. Rows 1 and 2 are bands of one level: the lower cell wins.
        Assert.AreEqual((byte?)23, Gray(table.GetEffectiveCellFormat(1, 1).BorderTop));
        Assert.AreEqual((byte?)52, Gray(table.GetEffectiveCellFormat(1, 1).BorderBottom));

        // PowerPoint 16.0 does not draw a border that only the lower cell declares.
        table[2, 1].Format.SetDeclaredBorder(CellEdge.Top, Line(61));
        Assert.AreEqual((byte?)52, Gray(table.GetEffectiveCellFormat(1, 1).BorderBottom));

        table[1, 1].Format.SetDeclaredBorder(CellEdge.Bottom, Line(60));
        EffectiveValue<LineProperties?> shared = table.GetEffectiveCellFormat(2, 1).BorderTop;
        Assert.AreEqual((byte?)60, Gray(shared));
        Assert.AreEqual(SourceLevel.Declared, shared.Source);

        table[1, 1].Format.SetDeclaredBorder(CellEdge.Bottom, new LineProperties(fill: Fill.None));
        Assert.IsNull(table.GetEffectiveCellFormat(2, 1).BorderTop.Value);
    }

    [TestMethod]
    public void SharedEdge_BetweenColumns_IsTheRightBorderOfTheLeftCell()
    {
        using Presentation presentation = NewPresentation();
        (Table table, _) = TableStyleFixtures.Add(presentation, 1, 3);
        table[0, 0].Format.SetDeclaredBorder(CellEdge.Right, Line(60));
        table[0, 1].Format.SetDeclaredBorder(CellEdge.Left, Line(61));
        table[0, 2].Format.SetDeclaredBorder(CellEdge.Left, Line(62));

        Assert.AreEqual((byte?)60, Gray(table.GetEffectiveCellFormat(0, 1).BorderLeft));
        Assert.IsNull(table.GetEffectiveCellFormat(0, 1).BorderRight.Value);
    }

    [TestMethod]
    public void SharedEdge_OfTheFirstAndTheLastRow_IsTheFirstRows()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 2, 1, new TableOptions { FirstRow = true, LastRow = true });
        style[TableRegion.FirstRow] = Part(Borders(20));
        style[TableRegion.LastRow] = Part(Borders(30));

        Assert.AreEqual((byte?)23, Gray(table.GetEffectiveCellFormat(0, 0).BorderBottom));
        Assert.AreEqual((byte?)23, Gray(table.GetEffectiveCellFormat(1, 0).BorderTop));
    }

    [TestMethod]
    public void LineWithoutFill_IsNoBorder_AlsoOverALowerStyleLine()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 1, 2);
        style[TableRegion.WholeTable] = Part(Borders(10));
        table[0, 0].Format.SetDeclaredBorder(CellEdge.Top, new LineProperties(fill: Fill.None));
        table[0, 1].Format.SetDeclaredBorder(CellEdge.Top, new LineProperties(width: Primitives.Length.Zero));

        Assert.IsNull(table.GetEffectiveCellFormat(0, 0).BorderTop.Value);
        Assert.IsNull(table.GetEffectiveCellFormat(0, 1).BorderTop.Value);
        Assert.AreEqual(SourceLevel.Declared, table.GetEffectiveCellFormat(0, 0).BorderTop.Source);
    }

    // As PowerPoint 16.0 reports it: one box with one set of regions, the sides of the area deciding outer or inside.
    [TestMethod]
    public void MergeArea_UsesItsBoundary_NeverACoveredCell_AndTheDiagonalsOfTheOrigin()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 4, 3);
        style[TableRegion.WholeTable] = Part(Borders(10));
        Merge(table, 1, 1, 3, 2);
        table[3, 1].Format.SetDeclaredBorder(CellEdge.Left, Line(70));
        table[2, 2].Format.BorderDiagonalDown = Line(71);

        EffectiveCellFormat origin = table.GetEffectiveCellFormat(1, 1);
        EffectiveCellFormat end = table.GetEffectiveCellFormat(3, 2);

        AssertEdges(origin, 15, null, 14, null);
        AssertEdges(end, null, 11, null, 13);
        Assert.AreEqual((byte?)15, Gray(table.GetEffectiveCellFormat(3, 1).BorderLeft));
        Assert.AreEqual((byte?)15, Gray(table.GetEffectiveCellFormat(3, 0).BorderRight));
        Assert.AreEqual((byte?)16, Gray(origin.BorderDiagonalDown));
        Assert.IsNull(table.GetEffectiveCellFormat(2, 2).BorderDiagonalDown.Value);
    }

    // Measured in PowerPoint 16.0: the origin has the border of the first segment of an inner side, and of the whole of a side of the table.
    [TestMethod]
    public void MergeArea_BordersOfTheOriginAndOfTheNeighbors()
    {
        using Presentation presentation = NewPresentation();
        (Table table, _) = TableStyleFixtures.Add(presentation, 3, 3);
        Merge(table, 0, 0, 2, 2);
        table[0, 0].Format.SetDeclaredBorder(CellEdge.Right, Line(60));
        table[0, 0].Format.SetDeclaredBorder(CellEdge.Bottom, Line(61));
        table[0, 0].Format.SetDeclaredBorder(CellEdge.Top, Line(62));
        table[1, 1].Format.SetDeclaredBorder(CellEdge.Right, Line(63));
        table[1, 2].Format.SetDeclaredBorder(CellEdge.Left, Line(64));

        Assert.AreEqual((byte?)60, Gray(table.GetEffectiveCellFormat(0, 1).BorderRight));
        Assert.AreEqual((byte?)64, Gray(table.GetEffectiveCellFormat(1, 1).BorderRight));
        Assert.AreEqual((byte?)61, Gray(table.GetEffectiveCellFormat(1, 0).BorderBottom));
        Assert.IsNull(table.GetEffectiveCellFormat(1, 1).BorderBottom.Value);
        Assert.AreEqual((byte?)62, Gray(table.GetEffectiveCellFormat(0, 1).BorderTop));
    }

    [TestMethod]
    public void MergeArea_NeighborsSeeTheRegionsOfTheArea()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 4, 3, new TableOptions { FirstRow = true });
        style[TableRegion.WholeTable] = Part(Borders(10));
        style[TableRegion.FirstRow] = Part(Borders(20));
        Merge(table, 0, 0, 3, 1);

        // The area is part of the first row: its insideV line and bottom line reach down to row 2.
        Assert.AreEqual((byte?)25, Gray(table.GetEffectiveCellFormat(2, 1).BorderLeft));
        Assert.AreEqual((byte?)23, Gray(table.GetEffectiveCellFormat(3, 0).BorderTop));
    }

    private static void AssertEdges(EffectiveCellFormat format, byte? left, byte? right, byte? top, byte? bottom)
    {
        Assert.AreEqual((left, right, top, bottom), (Gray(format.BorderLeft), Gray(format.BorderRight), Gray(format.BorderTop), Gray(format.BorderBottom)));
    }
}
