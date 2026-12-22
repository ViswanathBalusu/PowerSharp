// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// The text area and the anchors (T12.09.01, FR-LYT-240 to FR-LYT-242). The rules were measured in PowerPoint 16.0 build 20625 with Arial at 20 pt,
/// boxes of 150 by 150, 150 by 80 and 20 by 10 pt and insets of 10, 6, 14 and 8 pt. Here a letter is 5 pt wide and a line 12 pt high.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AnchoringTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("abcdefgh-", 500), (" ", 250), ("\u05D0\u05D1", 500));
    private static readonly TextBoxSettings s_insets = new() { InsetLeftPt = 10, InsetTopPt = 6, InsetRightPt = 14, InsetBottomPt = 8 };

    [TestMethod]
    [Requirement("FR-LYT-241")]
    [DataRow(LayoutAnchor.Top, 0f)]
    [DataRow(LayoutAnchor.Center, 25f)]
    [DataRow(LayoutAnchor.Bottom, 50f)]
    [DataRow(LayoutAnchor.Justified, 50f)]
    [DataRow(LayoutAnchor.Distributed, 50f)]
    public void Block_IsPlacedByItsAnchor(LayoutAnchor anchor, float top)
    {
        // The area is 100 - 6 - 8 = 86 pt high, the three lines 36 pt.
        TextLayout layout = Layout(new SizeF(100, 100), s_insets with { Anchor = anchor }, Lines("a", "b", "c"));

        CollectionAssert.AreEqual(new[] { top, top + 12, top + 24 }, layout.Lines.Select(static l => l.Bounds.Y).ToArray());
        Assert.AreEqual(new RectangleF(0, top, 5, 36), layout.ContentBounds);
        Assert.AreEqual(new Vector2(10, 6 + top), Vector2.Transform(new Vector2(0, layout.Lines[0].Bounds.Y), layout.FrameTransform));
    }

    [TestMethod]
    [Requirement("FR-LYT-241")]
    [DataRow(LayoutAnchor.Top, 0f)]
    [DataRow(LayoutAnchor.Center, -5f)]
    [DataRow(LayoutAnchor.Bottom, -10f)]
    public void BlockHigherThanTheArea_ReachesOutOnTheOtherSideOfItsAnchor(LayoutAnchor anchor, float top)
    {
        TextLayout layout = Layout(new SizeF(100, 40), s_insets with { Anchor = anchor }, Lines("a", "b", "c"));

        Assert.AreEqual(top, layout.Lines[0].Bounds.Y, 1e-4f);
        Assert.AreEqual(top + 9.702f, layout.GlyphRuns[0].Run.Origin.Y, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-240")]
    [DataRow(LayoutAnchor.Top, 0f)]
    [DataRow(LayoutAnchor.Center, -12f)]
    [DataRow(LayoutAnchor.Bottom, -24f)]
    public void InsetsLargerThanTheShape_LeaveAPointBetweenThem(LayoutAnchor anchor, float top)
    {
        // 20 by 10 pt: the area would go from 10 to 6 and from 6 to 2, so it is the point (8, 4). Every cluster has its own line.
        TextLayout layout = Layout(new SizeF(20, 10), s_insets with { Anchor = anchor }, Lines("ab"));

        Assert.AreEqual(new Vector2(8, 4), layout.FrameTransform.Translation);
        CollectionAssert.AreEqual(new[] { top, top + 12 }, layout.Lines.Select(static l => l.Bounds.Y).ToArray());
        Assert.IsTrue(layout.Lines.All(static l => l.Bounds.X == 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-240")]
    public void EmptyRectangle_IsHandled()
    {
        TextLayout layout = Layout(default, new TextBoxSettings { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0, Anchor = LayoutAnchor.Center, AnchorCenter = true, Wrap = false }, Lines("ab"));

        Assert.AreEqual(new RectangleF(-5, -6, 10, 12), layout.ContentBounds);
        Assert.IsEmpty(Layout(default, s_insets with { AnchorCenter = true, Anchor = LayoutAnchor.Bottom }, []).Lines);
    }

    [TestMethod]
    [Requirement("FR-LYT-242")]
    [DataRow(LayoutAlignment.Left, 28f, 28f)]
    [DataRow(LayoutAlignment.Center, 33f, 28f)]
    [DataRow(LayoutAlignment.Right, 38f, 28f)]
    public void AnchorCenter_CentersTheWidestLineAndAlignsTheOthersInIt(LayoutAlignment alignment, float first, float second)
    {
        // The area is 100 - 10 - 14 = 76 pt wide, the lines 10 and 20 pt.
        TextLayout layout = Layout(new SizeF(100, 100), s_insets with { AnchorCenter = true }, Lines(new LayoutParagraphStyle { Alignment = alignment }, "ab", "abcd"));

        Assert.AreEqual(first, layout.Lines[0].Bounds.X, 1e-4f);
        Assert.AreEqual(second, layout.Lines[1].Bounds.X, 1e-4f);
        Assert.AreEqual(first, layout.GlyphRuns[0].Run.Origin.X, 1e-4f);
        Assert.AreEqual(0, layout.HitTest(new PointF(first + 1, 5)).Start);
    }

    [TestMethod]
    [Requirement("FR-LYT-242")]
    public void AnchorCenter_CountsTheMarginsAndTheBullet()
    {
        var indented = new LayoutParagraphStyle { MarginLeftPt = 16, IndentPt = -16 };
        LayoutParagraph bullet = Paragraph(indented, ("ab", Style("Latin"))) with { Bullet = new LayoutBullet { Kind = LayoutBulletKind.Text, Text = "-", Style = Style("Latin") } };
        LayoutParagraph margin = Paragraph(new LayoutParagraphStyle { MarginRightPt = 20 }, ("abcd", Style("Latin")));

        // 16 + 10 pt, and 20 + 20 pt: the block is 40 pt wide.
        TextLayout layout = Layout(new SizeF(100, 100), s_insets with { AnchorCenter = true }, [bullet, margin]);

        Assert.AreEqual(18f, layout.Bullets.Single().GlyphRuns.Single().Run.Origin.X, 1e-4f);
        Assert.AreEqual(34f, layout.Lines[0].Bounds.X, 1e-4f);
        Assert.AreEqual(18f, layout.Lines[1].Bounds.X, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-242")]
    public void AnchorCenter_LineWiderThanTheArea_ReachesOutOnBothSides()
    {
        // 30 pt of text in 16 pt.
        TextLayout layout = Layout(new SizeF(40, 40), s_insets with { AnchorCenter = true, Wrap = false }, Lines("abcdef"));

        Assert.AreEqual(-7f, layout.Lines[0].Bounds.X, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-242")]
    public void AnchorCenter_JustifiedLinesFillTheArea()
    {
        TextLayout layout = Layout(new SizeF(54, 100), s_insets with { AnchorCenter = true }, Lines(new LayoutParagraphStyle { Alignment = LayoutAlignment.Justify }, "ab ab ab"));

        Assert.AreEqual(new RectangleF(0, 0, 30, 12), layout.Lines[0].Bounds);
        Assert.AreEqual(0f, layout.Lines[1].Bounds.X, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-242")]
    public void AnchorCenter_RightToLeftParagraph_KeepsItsBulletAtTheRight()
    {
        var style = new LayoutParagraphStyle { MarginLeftPt = 16, IndentPt = -16, RightToLeft = true, Alignment = LayoutAlignment.Right };
        LayoutParagraph paragraph = Paragraph(style, ("\u05D0\u05D1", Style("Latin"))) with { Bullet = new LayoutBullet { Kind = LayoutBulletKind.Text, Text = "-", Style = Style("Latin") } };

        // The block of 26 pt goes from 25 to 51.
        TextLayout layout = Layout(new SizeF(100, 100), s_insets with { AnchorCenter = true }, [paragraph]);

        Assert.AreEqual(25f, layout.Lines[0].Bounds.X, 1e-4f);
        Assert.AreEqual(46f, layout.Bullets.Single().GlyphRuns.Single().Run.Origin.X, 1e-4f);
    }

    private static LayoutParagraph[] Lines(params string[] texts)
    {
        return Lines(new LayoutParagraphStyle(), texts);
    }

    private static LayoutParagraph[] Lines(LayoutParagraphStyle style, params string[] texts)
    {
        return Array.ConvertAll(texts, text => Paragraph(style, (text, Style("Latin"))));
    }

    private static TextLayout Layout(SizeF rectangle, TextBoxSettings box, LayoutParagraph[] paragraphs)
    {
        using FontProvider provider = Provider(s_font);
        return TextLayoutEngine.Layout(new TextLayoutInput { TextRectangle = rectangle, Box = box, Paragraphs = paragraphs }, provider);
    }
}
