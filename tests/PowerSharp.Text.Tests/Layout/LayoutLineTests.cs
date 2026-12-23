// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>What a line tells about itself (FR-LYT-313). At 10 pt a letter is 5 pt wide and a space 2.5 pt.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-313")]
public sealed class LayoutLineTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("abcdefghijklmnopqrstuvwxyz", 500), (" ", 250));
    private static readonly TextBoxSettings s_twoColumns = NoInsets with { ColumnCount = 2, ColumnSpacingPt = 10 };

    [TestMethod]
    [DataRow("ab cd", LineEndReason.Opportunity)]
    [DataRow("abcd", LineEndReason.Emergency)]
    [DataRow("ab", LineEndReason.ParagraphEnd)]
    public void EndReason_OfTheFirstLine(string text, LineEndReason expected)
    {
        TextLayout layout = LayOut(s_font, 12, 100, NoInsets, Paragraphs(null, text));

        Assert.AreEqual(expected, layout.Lines[0].EndReason);
        Assert.AreEqual(LineEndReason.ParagraphEnd, layout.Lines[^1].EndReason);
    }

    [TestMethod]
    public void EndReason_OfALineBreak()
    {
        LayoutRunStyle style = Style("Latin");
        TextLayout layout = LayOut(s_font, 100, 100, NoInsets, Paragraph(null, ("ab", style), ("\v", style), ("cd", style)));

        CollectionAssert.AreEqual(new[] { LineEndReason.LineBreak, LineEndReason.ParagraphEnd }, Reasons(layout));
    }

    [TestMethod]
    public void EndReason_OfATab()
    {
        // The word does not fit behind the stop at 20 pt; the line ends before the tab, and the tab leads the next one.
        var style = new LayoutParagraphStyle { TabStops = [new LayoutTabStop(20, LayoutTabAlignment.Left)] };
        TextLayout layout = LayOut(s_font, 24, 100, NoInsets, Paragraphs(style, "a\tbcd"));

        Assert.AreEqual((0, 1, LineEndReason.Tab), (layout.Lines[0].Start, layout.Lines[0].Length, layout.Lines[0].EndReason));
    }

    [TestMethod]
    public void EndReason_AtTheEndOfAColumn()
    {
        // Two lines fit in a column of 20 pt width.
        TextLayout layout = LayOut(s_font, 50, 24, s_twoColumns, Paragraphs(null, "abc abc abc abc"));

        CollectionAssert.AreEqual(new[] { LineEndReason.Opportunity, LineEndReason.ColumnEnd, LineEndReason.Opportunity, LineEndReason.ParagraphEnd }, Reasons(layout));
    }

    [TestMethod]
    public void EndOfAColumn_DoesNotHideTheOtherReasons()
    {
        TextLayout word = LayOut(s_font, 50, 12, s_twoColumns, Paragraphs(null, "abcdef"));
        TextLayout paragraphs = LayOut(s_font, 50, 12, s_twoColumns, Paragraphs(null, "ab", "cd"));

        CollectionAssert.AreEqual(new[] { LineEndReason.Emergency, LineEndReason.ParagraphEnd }, Reasons(word));
        CollectionAssert.AreEqual(new[] { LineEndReason.ParagraphEnd, LineEndReason.ParagraphEnd }, Reasons(paragraphs));
    }

    [TestMethod]
    [Requirement("FR-LYT-203")]
    public void JustificationRatio_IsTheWidthOverTheNaturalWidth()
    {
        // "abcd efgh" is 42.5 pt wide and fills 50 pt.
        TextLayout layout = LayOut(s_font, 50, 100, NoInsets, Paragraphs(new LayoutParagraphStyle { Alignment = LayoutAlignment.Justify }, "abcd efgh abcd"));

        Assert.AreEqual(50f / 42.5f, layout.Lines[0].JustificationRatio, 1e-4f);
        Assert.AreEqual(1f, layout.Lines[1].JustificationRatio);
        Assert.AreEqual(1f, LayOut(s_font, 50, 100, NoInsets, Paragraphs(null, "abcd efgh abcd")).Lines[0].JustificationRatio);
    }

    [TestMethod]
    [Requirement("FR-LYT-310")]
    public void Line_HasItsTextBoxAndBaseline()
    {
        TextLayout layout = LayOut(s_font, 24, 100, NoInsets, Paragraphs(null, "abc abc"));

        LayoutLine second = layout.Lines[1];
        Assert.AreEqual((0, 4, 3), (second.ParagraphIndex, second.Start, second.Length));
        Assert.AreEqual(new RectangleF(0, 12, 15, 12), second.Bounds);
        Assert.AreEqual(second.Bounds.Top + second.AscentPt, second.BaselinePt, 0.01f + second.Bounds.Height - second.AscentPt - second.DescentPt);
        Assert.AreEqual(4, layout.Lines[0].Length, "The space at the end belongs to the line.");
    }

    private static LineEndReason[] Reasons(TextLayout layout)
    {
        return [.. layout.Lines.Select(static l => l.EndReason)];
    }
}
