// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Tables;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Tests.Tables;

[TestClass]
public sealed class CellBoundsTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-TBL-135")]
    public void The_text_bounds_follow_the_margins_and_the_anchor()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([50, 100], [20, 100]);
        TableTestDeck.Write(table[0, 0], "a");
        TableTestDeck.Write(table[1, 1], "aaa").Format.Anchor = TextAnchor.Bottom;

        CellLayout cell = deck.Layout(table).GetCell(1, 1);

        CollectionAssert.AreEqual(new double[] { 50, 31.2, 100, 100 }, TableTestDeck.Points(cell.Bounds));
        CollectionAssert.AreEqual(new double[] { 57.2, 103.6, 30, 24 }, TableTestDeck.Points(cell.TextBounds));
        Assert.AreEqual(31.2, cell.MinimalHeight.ToPoints(), 0.01);
        Assert.IsFalse(cell.Overflows);
    }

    [TestMethod]
    public void Text_that_is_wider_than_its_cell_overflows()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([20, 100], [40]);
        TableTestDeck.Write(table[0, 0], "aa", 24);
        TableTestDeck.Write(table[0, 1], "aaaaaaaaaaaaaaaaaaaa").Format.Vertical = VerticalTextKind.Vertical;

        TableLayout layout = deck.Layout(table);

        Assert.IsTrue(layout.GetCell(0, 0).Overflows);
        Assert.IsTrue(layout.GetCell(0, 1).Overflows);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-TBL-008")]
    public void A_cell_tells_its_place_with_a_layout_service()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([50, 100, 30], [20, 100]);
        TableTestDeck.Write(table[0, 0], "a");
        TableTestDeck.Write(table[1, 1], "a\nb");
        MergeMap.SetArea(table, new TableRange(1, 1, 1, 2));
        long version = deck.Presentation.Version;
        LayoutServices services = RenderingLayoutServices.Create(deck.Fonts);

        TableCellBounds bounds = table[1, 1].GetBounds(services)!.Value;

        CollectionAssert.AreEqual(
            new double[] { 50, 31.2, 130, 100, 55.2 },
            TableTestDeck.Points([bounds.OffsetX, bounds.OffsetY, bounds.Width, bounds.Height, bounds.MinimalHeight]));
        Assert.AreEqual(bounds, table[1, 2].GetBounds(services));
        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(20, table.Rows[0].Height.ToPoints());
        Assert.IsNull(table[1, 1].GetBounds(LayoutServices.None));
    }

    [TestMethod]
    public void A_position_outside_of_the_grid_has_no_cell()
    {
        using var deck = new TableTestDeck();
        TableLayout layout = deck.Layout(deck.Add([50], [20]));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetCell(1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetCell(0, 1));
    }
}
