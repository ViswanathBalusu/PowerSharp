// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Rendering.Tables;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Tests.Tables;

[TestClass]
[TestProperty("Requirement", "FR-TBL-131")]
public sealed class RowHeightSolverTests
{
    [TestMethod]
    public void Rows_grow_to_their_text_and_keep_a_larger_height()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 100], [20, 100, 20]);
        TableTestDeck.Write(table[0, 0], "a");
        TableTestDeck.Write(table[0, 1], "a\nb\nc");
        TableTestDeck.Write(table[1, 0], "a");
        TableTestDeck.Write(table[2, 0], string.Empty, 10);
        TableTestDeck.Write(table[2, 1], string.Empty, 30);

        TableLayout layout = deck.Layout(table);

        // 3 · 24 + 7.2; as declared; 36 + 7.2.
        CollectionAssert.AreEqual(new double[] { 79.2, 100, 43.2 }, TableTestDeck.Points(layout.EffectiveRowHeights));
        CollectionAssert.AreEqual(new double[] { 0, 79.2, 179.2 }, TableTestDeck.Points(layout.RowOffsets));
    }

    [TestMethod]
    public void Margins_count()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [20]);
        TableTestDeck.Write(table[0, 0], "a").Format.MarginTop = Length.FromPoints(10);
        table[0, 0].Format.MarginBottom = Length.FromPoints(1);

        CollectionAssert.AreEqual(new double[] { 35 }, TableTestDeck.Points(deck.Layout(table).EffectiveRowHeights));
    }

    // PowerPoint 16.0: rows of 20 pt with a cell over the last two rows are 21.6, 21.6 and 177.6 pt high.
    [TestMethod]
    public void What_a_merged_cell_lacks_goes_to_its_last_row()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 100], [40, 40, 40, 40]);
        MergeMap.SetArea(table, new TableRange(1, 0, 2, 1));
        TableTestDeck.Write(table[1, 0], "a\nb\nc\nd\ne");
        TableTestDeck.Write(table[1, 1], "a\nb");

        // Row 1 needs 55.2 for its own cell; the area needs 127.2.
        CollectionAssert.AreEqual(new double[] { 40, 55.2, 72, 40 }, TableTestDeck.Points(deck.Layout(table).EffectiveRowHeights));
    }

    [TestMethod]
    public void The_text_of_a_covered_cell_does_not_count()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 100], [40]);
        TableTestDeck.Write(table[0, 0], "a");
        TableTestDeck.Write(table[0, 1], "a\nb\nc\nd");
        MergeMap.SetArea(table, new TableRange(0, 0, 1, 2));

        CollectionAssert.AreEqual(new double[] { 40 }, TableTestDeck.Points(deck.Layout(table).EffectiveRowHeights));
    }

    // PowerPoint 16.0: vertical text wraps to the height of the row and never makes it higher; a row with nothing else is at least 2 pt and the margins high.
    [TestMethod]
    [DataRow(VerticalTextKind.Vertical)]
    [DataRow(VerticalTextKind.Vertical270)]
    [DataRow(VerticalTextKind.EastAsianVertical)]
    [DataRow(VerticalTextKind.WordArtVertical)]
    public void Vertical_text_does_not_grow_a_row(VerticalTextKind vertical)
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([200, 100], [57.2, 1]);
        for (int row = 0; row < 2; row++)
        {
            TableTestDeck.Write(table[row, 0], "aaaaaaaaaa aaaa").Format.Vertical = vertical;
            TableTestDeck.Write(table[row, 1], "a").Format.Vertical = vertical;
        }

        double[] heights = TableTestDeck.Points(deck.Layout(table).EffectiveRowHeights);
        Assert.AreEqual(57.2, heights[0]);
        Assert.AreEqual(9.2, heights[1]);
    }

    [TestMethod]
    public void Vertical_text_wraps_to_the_height_that_other_cells_give_the_row()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([200, 100], [20]);
        TableTestDeck.Write(table[0, 0], "aaaaa aaaaa").Format.Vertical = VerticalTextKind.Vertical;
        TableTestDeck.Write(table[0, 1], "a\nb\nc");

        // 72 pt between the margins hold one word of 50 pt: two lines, which are 48 pt wide from the right margin.
        CollectionAssert.AreEqual(new double[] { 144.8, 3.6, 48, 50 }, TableTestDeck.Points(deck.Layout(table).GetCell(0, 0).TextBounds));
    }

    [TestMethod]
    public void Needs_of_overlapping_spans_are_met_in_the_order_of_their_last_rows()
    {
        long[] declared = [10_000, 10_000, 10_000];
        long[] heights = RowHeightSolver.SolveRows(declared, [new(1, 2, 90_000), new(0, 2, 50_000), new(0, 1, 5_000)]);

        Assert.AreEqual("10000 40000 50000", string.Join(' ', heights));
    }
}
