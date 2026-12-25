// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;
using static PowerSharp.Rendering.Tests.Scene.Tables.TableDrawing;

namespace PowerSharp.Rendering.Tests.Scene.Tables;

/// <summary>The rules were measured in PowerPoint 16.0 build 20625 with translucent lines; the lengths here are worked out by hand.</summary>
[TestClass]
[TestProperty("Requirement", "RR-TBL-005")]
[TestProperty("Requirement", "RR-TBL-006")]
public sealed class BorderPainterTests
{
    [TestMethod]
    public void Edges_are_drawn_once_and_reach_half_of_the_crossing_line_further()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([50, 50], [40, 40]);
        for (int row = 0; row < 2; row++)
        {
            for (int column = 0; column < 2; column++)
            {
                CellFormat format = table[row, column].Format;
                format.SetDeclaredBorder(CellEdge.Left, Line(8, 1));
                format.SetDeclaredBorder(CellEdge.Right, Line(8, 1));
                format.SetDeclaredBorder(CellEdge.Top, Line(4, 2));
                format.SetDeclaredBorder(CellEdge.Bottom, Line(4, 2));
            }
        }

        // Inner lines first, then left, right, top and bottom.
        AssertList(
            deck,
            "line 150 48 150 132 8 r1",
            "line 96 90 204 90 4 r2",
            "line 100 48 100 132 8 r1",
            "line 200 48 200 132 8 r1",
            "line 96 50 204 50 4 r2",
            "line 96 130 204 130 4 r2");
    }

    [TestMethod]
    public void A_line_without_a_crossing_line_ends_at_the_grid_point()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([50, 50, 50], [40, 40]);
        table[0, 1].Format.SetDeclaredBorder(CellEdge.Bottom, Line(6, 1));

        AssertList(deck, "line 150 90 200 90 6 r1");
    }

    // The wider of two different lines reaches as far as the crossing line, and the narrower one starts there.
    [TestMethod]
    [DataRow(30, 10, "line 150 50 150 96 30 r1", "line 150 96 150 130 10 r2")]
    [DataRow(10, 30, "line 150 50 150 84 10 r1", "line 150 84 150 130 30 r2")]
    [DataRow(10, 10, "line 150 50 150 90 10 r1", "line 150 90 150 130 10 r2")]
    public void Different_lines_meet_at_a_crossing(double upper, double lower, string first, string second)
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([50, 50], [40, 40]);
        table[0, 0].Format.SetDeclaredBorder(CellEdge.Right, Line(upper, 1));
        table[1, 0].Format.SetDeclaredBorder(CellEdge.Right, Line(lower, 2));
        table[0, 0].Format.SetDeclaredBorder(CellEdge.Bottom, Line(12, 3));

        string[] items = List(Build(deck));

        Assert.AreEqual(first, items[0]);
        Assert.AreEqual(second, items[1]);
    }

    [TestMethod]
    [TestProperty("Requirement", "RR-TBL-007")]
    public void Diagonals_cross_the_merged_area_and_lie_above_the_borders()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([50, 50], [40, 40]);
        table[0, 0].Format.BorderDiagonalDown = Line(3, 1);
        table[0, 0].Format.BorderDiagonalUp = Line(3, 2);
        table[0, 0].Format.SetDeclaredBorder(CellEdge.Left, Line(5, 3));
        MergeMap.SetArea(table, new TableRange(0, 0, 2, 2));

        AssertList(deck, "line 100 50 100 130 5 r3", "line 100 50 200 130 3 r1", "line 200 50 100 130 3 r2");
    }

    [TestMethod]
    [TestProperty("Requirement", "RR-TBL-012")]
    public void In_a_right_to_left_table_left_borders_are_at_the_right()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([30, 70], [40]);
        table.Options = table.Options with { RightToLeft = true };
        table[0, 0].Format.SetDeclaredBorder(CellEdge.Left, Line(4, 1));
        table[0, 0].Format.SetDeclaredBorder(CellEdge.Top, Line(2, 2));
        table[0, 1].Format.BorderDiagonalDown = Line(1, 3);

        AssertList(deck, "line 200 49 200 90 4 r1", "line 170 50 202 50 2 r2", "line 170 50 100 90 1 r3");
    }

    [TestMethod]
    public void A_line_that_two_thick_lines_cover_is_not_drawn()
    {
        LineProperties thin = Line(1, 1);
        LineProperties thick = Line(10, 2);
        LineProperties?[][] along = [[thick, thin, thick]];
        LineProperties?[][] across = [[null], [Line(8, 3)], [Line(8, 3)], [null]];

        List<Rendering.Scene.BorderRun> runs = Rendering.Scene.BorderPainter.FindRuns(along, across, 0);

        Assert.AreEqual("0-1 0 4|1-2 -4 -4|2-3 4 0", string.Join('|', runs.Select(static run => $"{run.First}-{run.Last} {run.StartExtension} {run.EndExtension}")));
    }
}
