// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tables;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Tests.Tables;

[TestClass]
public sealed class CellTextMeasurerTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-TBL-132")]
    [DataRow("aaaa aaaa", 104.4, 1)]
    [DataRow("aaaa aaaa", 104.3, 2)]
    [DataRow("aaaaaaaaaa", 64.4, 2)]
    public void Text_wraps_between_the_margins(string text, double width, int lines)
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([width], [10]);
        TableTestDeck.Write(table[0, 0], text);

        CellText measured = Measure(deck, table);

        Assert.HasCount(lines, measured.Layout.Lines);
        Assert.AreEqual(24 * lines, measured.BlockHeight, 0.01);
    }

    // PowerPoint 16.0 has six lines in a cell with 2 pt between its margins: the space hangs after the third character.
    [TestMethod]
    public void A_space_after_a_broken_word_has_no_line_of_its_own()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([16.4], [10]);
        TableTestDeck.Write(table[0, 0], "abc def");

        Assert.AreEqual("0+1 1+1 2+2 4+1 5+1 6+1", string.Join(' ', Measure(deck, table).Layout.Lines.Select(static line => $"{line.Start}+{line.Length}")));
    }

    [TestMethod]
    public void An_empty_cell_has_one_line_of_its_paragraph_mark()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [10]);
        TableTestDeck.Write(table[0, 0], string.Empty, 30);

        Assert.AreEqual(36, Measure(deck, table).BlockHeight, 0.01);
    }

    [TestMethod]
    public void A_cell_without_a_body_has_one_line()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [10]);

        Assert.HasCount(1, Measure(deck, table).Layout.Lines);
    }

    // PowerPoint 16.0 ignores these settings of the body in a cell.
    [TestMethod]
    public void The_body_properties_do_not_change_the_text_box_of_a_cell()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([64.4], [10]);
        TableTestDeck.Write(table[0, 0], "aaaaa aaaaa");
        TextBodyProperties properties = table[0, 0].TextBody!.Properties;
        properties.Wrap = TextWrapping.None;
        properties.ColumnCount = 2;
        properties.InsetLeft = Length.FromPoints(30);
        properties.Rotation = Angle.FromDegrees(45);
        properties.Autofit = new Autofit.Normal(Ratio.FromFraction(0.5), null);

        CellText measured = Measure(deck, table);

        Assert.HasCount(2, measured.Layout.Lines);
        Assert.AreEqual(48, measured.BlockHeight, 0.01);
        Assert.AreEqual(7.2, measured.GetBounds().X, 0.01);
    }

    private static CellText Measure(TableTestDeck deck, Table table)
    {
        var size = new SizeF((float)table.Columns[0].Width.ToPoints(), (float)table.Rows[0].Height.ToPoints());
        return CellTextMeasurer.Create(deck.Fonts).Measure(table[0, 0], CellBox.Of(table.GetEffectiveCellFormat(0, 0)), size);
    }
}
