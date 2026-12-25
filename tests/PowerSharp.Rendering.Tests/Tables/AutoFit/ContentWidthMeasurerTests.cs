// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Rendering.Tables;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Tests.Tables.AutoFit;

[TestClass]
[TestProperty("Requirement", "FR-TBL-150")]
public sealed class ContentWidthMeasurerTests
{
    // The margins are 14.4 pt and a character is 10 pt wide.
    [TestMethod]
    public void A_cell_needs_its_widest_word_and_its_widest_paragraph()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([50, 50], [20, 20]);
        TableTestDeck.Write(table[0, 0], "aa aaaa\naaaaa");
        TableTestDeck.Write(table[1, 0], "a a");
        TableTestDeck.Write(table[0, 1], string.Empty);

        TableContentWidths widths = ContentWidthMeasurer.Measure(table, deck.Fonts, CancellationToken.None);

        // "aa aaaa" is seven characters wide, with the space as wide as a letter.
        Check(64.4, 84.4, widths.Columns[0]);
        Check(24.4, 44.4, widths.Cells[2].Width);
        Check(16.4, 16.4, widths.Columns[1]);
    }

    [TestMethod]
    public void Vertical_text_needs_the_width_of_its_lines()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([50], [67.2]);
        TableTestDeck.Write(table[0, 0], "aaaaa aaaaa aa").Format.Vertical = VerticalTextKind.Vertical;

        // 60 pt between the margins hold one word per line: three lines of 24 pt.
        Check(86.4, 86.4, ContentWidthMeasurer.Measure(table, deck.Fonts, CancellationToken.None).Columns[0]);
    }

    [TestMethod]
    public void What_a_merged_cell_needs_more_is_spread_in_proportion_to_the_maximum_widths()
    {
        ContentWidth[] columns = ContentWidthMeasurer.CombineColumns(
            3,
            [
                (new TableRange(0, 0, 1, 2), new ContentWidth(700, 1000)),
                (new TableRange(1, 0, 1, 1), new ContentWidth(100, 100)),
                (new TableRange(1, 1, 1, 1), new ContentWidth(200, 300)),
                (new TableRange(1, 2, 1, 1), new ContentWidth(50, 60)),
            ]);

        // 600 and 400 more, each as 1 to 3.
        Assert.AreEqual(new ContentWidth(200, 250), columns[0]);
        Assert.AreEqual(new ContentWidth(500, 750), columns[1]);
        Assert.AreEqual(new ContentWidth(50, 60), columns[2]);
    }

    [TestMethod]
    public void Columns_without_cells_of_their_own_share_equally()
    {
        ContentWidth[] columns = ContentWidthMeasurer.CombineColumns(3, [(new TableRange(0, 0, 1, 3), new ContentWidth(100, 200))]);

        Assert.AreEqual("33/66 33/66 34/68", string.Join(' ', columns.Select(static column => $"{column.Minimum}/{column.Maximum}")));
    }

    private static void Check(double minimum, double maximum, ContentWidth actual)
    {
        Assert.AreEqual(minimum, new Length(actual.Minimum).ToPoints(), 0.03);
        Assert.AreEqual(maximum, new Length(actual.Maximum).ToPoints(), 0.03);
    }
}
