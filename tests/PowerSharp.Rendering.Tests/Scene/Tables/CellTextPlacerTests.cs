// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tables;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Tables;
using static PowerSharp.Rendering.Tests.Scene.Tables.TableDrawing;

namespace PowerSharp.Rendering.Tests.Scene.Tables;

[TestClass]
[TestProperty("Requirement", "RR-TBL-008")]
public sealed class CellTextPlacerTests
{
    // A line is 24 pt high; the cell has 100 pt and margins of 3.6 pt. PowerPoint 16.0 shows "just" and "dist" as bottom.
    [TestMethod]
    [DataRow(TextAnchor.Top, 3.6)]
    [DataRow(TextAnchor.Center, 38)]
    [DataRow(TextAnchor.Bottom, 72.4)]
    [DataRow(TextAnchor.Justified, 72.4)]
    [DataRow(TextAnchor.Distributed, 72.4)]
    public void The_anchor_places_the_text(TextAnchor anchor, double top)
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [100]);
        TableTestDeck.Write(table[0, 0], "aa").Format.Anchor = anchor;

        CollectionAssert.AreEqual(new[] { 7.2, top, 20, 24 }, TableTestDeck.Points(deck.Layout(table).Cells[0].TextBounds));
    }

    [TestMethod]
    public void Anchor_center_moves_the_block_and_not_its_lines()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [100]);
        TableTestDeck.Write(table[0, 0], "aaaa\na").Format.AnchorCenter = true;

        CollectionAssert.AreEqual(new[] { 30, 3.6, 40, 48 }, TableTestDeck.Points(deck.Layout(table).Cells[0].TextBounds));
    }

    [TestMethod]
    [TestProperty("Requirement", "RR-TBL-011")]
    public void Texts_are_in_the_grown_rows()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [10, 10]);
        TableTestDeck.Write(table[0, 0], "a\nb");
        TableTestDeck.Write(table[1, 0], "c");

        // The first row is 2 · 24 + 7.2 high.
        AssertList(deck, "text 107.2 53.6", "text 107.2 108.8");
    }

    // PowerPoint 16.0 cuts no horizontal or turned text, although "clip" is the default.
    [TestMethod]
    [TestProperty("Requirement", "RR-TBL-009")]
    [DataRow(VerticalTextKind.Horizontal, null, false)]
    [DataRow(VerticalTextKind.Vertical, null, false)]
    [DataRow(VerticalTextKind.Vertical270, TextHorizontalOverflow.Clip, false)]
    [DataRow(VerticalTextKind.WordArtVertical, null, true)]
    [DataRow(VerticalTextKind.WordArtVerticalRtl, TextHorizontalOverflow.Clip, true)]
    [DataRow(VerticalTextKind.WordArtVertical, TextHorizontalOverflow.Overflow, false)]
    public void Only_stacked_text_is_cut(VerticalTextKind vertical, TextHorizontalOverflow? overflow, bool cuts)
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([60], [40]);
        TableTestDeck.Write(table[0, 0], "aaaaaaaaaaaaaaaaaaaa").Format.Vertical = vertical;
        table[0, 0].Format.HorizontalOverflow = overflow;

        Assert.AreEqual(cuts, List(Build(deck)).Contains("clip"));
    }

    // Three lines of 24 pt in 45.6 pt: the second one starts inside and stays whole, the third starts beyond.
    [TestMethod]
    [DataRow(VerticalTextKind.WordArtVertical)]
    [DataRow(VerticalTextKind.WordArtVerticalRtl)]
    public void The_cut_is_after_the_last_line_that_starts_inside(VerticalTextKind vertical)
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([50], [31.2]);
        TableTestDeck.Write(table[0, 0], "abc").Format.Vertical = vertical;
        CellText text = TableLayoutEngine.Build(table, CellTextMeasurer.Create(deck.Fonts), CancellationToken.None).Texts[0];
        Assert.HasCount(3, text.Layout.Lines);

        Primitives.Geometry.RectangleF clip = CellTextPlacer.GetClip(text, new Primitives.Geometry.SizeF(50, 31.2f))!.Value;

        Assert.AreEqual("in in out", string.Join(' ', text.Layout.Lines.Select(line =>
            line.Bounds.Top >= clip.Top - 0.01f && line.Bounds.Bottom <= clip.Bottom + 0.01f ? "in" : "out")));
    }
}
