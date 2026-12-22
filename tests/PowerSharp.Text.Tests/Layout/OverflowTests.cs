// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// Text that does not fit (T12.09.02, FR-LYT-243, FR-LYT-244, FR-LYT-248, RR-LYT-004, RR-LYT-015). The rules were measured in PowerPoint 16.0 build
/// 20625. Letters are 5 pt wide, spaces 2.5 pt, the ellipsis 10 pt, and lines are 12 pt high.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class OverflowTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("abcdefgh-", 500), (" ", 250), ("\u05D0\u05D1", 400), ("\u2026", 1000));
    private static readonly TextBoxSettings s_ellipsis = NoInsets with { VerticalOverflow = LayoutVerticalOverflow.Ellipsis };

    [TestMethod]
    [Requirement("FR-LYT-243")]
    [Requirement("FR-LYT-248")]
    [DataRow(LayoutVerticalOverflow.Overflow, LayoutAnchor.Top, 5, 0f)]
    [DataRow(LayoutVerticalOverflow.Overflow, LayoutAnchor.Center, 5, -10f)]
    [DataRow(LayoutVerticalOverflow.Overflow, LayoutAnchor.Bottom, 5, -20f)]
    [DataRow(LayoutVerticalOverflow.Clip, LayoutAnchor.Top, 3, 0f)]
    [DataRow(LayoutVerticalOverflow.Clip, LayoutAnchor.Center, 3, 2f)]
    [DataRow(LayoutVerticalOverflow.Clip, LayoutAnchor.Bottom, 3, 4f)]
    [DataRow(LayoutVerticalOverflow.Ellipsis, LayoutAnchor.Top, 3, 0f)]
    [DataRow(LayoutVerticalOverflow.Ellipsis, LayoutAnchor.Center, 3, 2f)]
    [DataRow(LayoutVerticalOverflow.Ellipsis, LayoutAnchor.Bottom, 3, 4f)]
    public void LinesThatDoNotFit_AreHiddenBeforeTheBlockIsAnchored(LayoutVerticalOverflow mode, LayoutAnchor anchor, int lines, float top)
    {
        TextLayout layout = LayOut(s_font, 100, 40, NoInsets with { VerticalOverflow = mode, Anchor = anchor }, Paragraphs(null, "a", "b", "c", "d", "e"));

        Assert.HasCount(lines, layout.Lines);
        Assert.AreEqual(new RectangleF(0, top, mode == LayoutVerticalOverflow.Ellipsis ? 15 : 5, 12 * lines), layout.ContentBounds);
        Assert.IsFalse(layout.Overflow.Fits);
        Assert.AreEqual(20f, layout.Overflow.ExcessHeightPt, 1e-4f);
        Assert.AreEqual(0f, layout.Overflow.ExcessWidthPt);
        Assert.AreEqual(5 - lines, layout.Overflow.HiddenLineCount);
        Assert.AreEqual(lines == 5 ? (-1, -1) : (3, 0), (layout.Overflow.FirstHiddenParagraph, layout.Overflow.FirstHiddenOffset));
        Assert.AreEqual(mode == LayoutVerticalOverflow.Ellipsis ? "a|b|c|\u2026" : lines == 3 ? "a|b|c" : "a|b|c|d|e", Texts(layout));
    }

    [TestMethod]
    [Requirement("FR-LYT-248")]
    [DataRow(LayoutVerticalOverflow.Overflow)]
    [DataRow(LayoutVerticalOverflow.Clip)]
    [DataRow(LayoutVerticalOverflow.Ellipsis)]
    public void TextThatFits_IsTheSameInEveryMode(LayoutVerticalOverflow mode)
    {
        TextLayout layout = LayOut(s_font, 100, 36, NoInsets with { VerticalOverflow = mode }, Paragraphs(null, "a", "b", "c"));

        Assert.AreEqual("a|b|c", Texts(layout));
        Assert.AreEqual((true, 0f, 0f, 0, -1, -1), (layout.Overflow.Fits, layout.Overflow.ExcessHeightPt, layout.Overflow.ExcessWidthPt, layout.Overflow.HiddenLineCount, layout.Overflow.FirstHiddenParagraph, layout.Overflow.FirstHiddenOffset));
    }

    [TestMethod]
    [Requirement("FR-LYT-243")]
    public void SpaceAfterTheLastVisibleLine_BelongsToTheBlock()
    {
        // The lines end at 12, 29 and 46 pt; the block of two has 34 pt with the 5 pt behind it.
        TextLayout layout = LayOut(s_font, 100, 40, NoInsets with { VerticalOverflow = LayoutVerticalOverflow.Clip, Anchor = LayoutAnchor.Bottom }, Paragraphs(new LayoutParagraphStyle { SpaceAfter = new LayoutSpacing(IsPoints: true, 5) }, "a", "b", "c"));

        Assert.AreEqual("6 23", string.Join(' ', layout.Lines.Select(static l => l.Bounds.Y)));
    }

    [TestMethod]
    [Requirement("FR-LYT-243")]
    [DataRow(LayoutVerticalOverflow.Clip)]
    [DataRow(LayoutVerticalOverflow.Ellipsis)]
    public void TheFirstLine_AlwaysStays(LayoutVerticalOverflow mode)
    {
        TextLayout one = LayOut(s_font, 100, 5, NoInsets with { VerticalOverflow = mode }, Paragraphs(null, "a"));
        TextLayout two = LayOut(s_font, 100, 5, NoInsets with { VerticalOverflow = mode }, Paragraphs(null, "a", "b"));

        Assert.AreEqual("a", Texts(one));
        Assert.AreEqual((false, 7f, 0), (one.Overflow.Fits, one.Overflow.ExcessHeightPt, one.Overflow.HiddenLineCount));
        Assert.HasCount(1, two.Lines);
        Assert.AreEqual(1, two.Overflow.HiddenLineCount);
    }

    [TestMethod]
    [Requirement("RR-LYT-015")]
    [DataRow("ab cd ef gh", 45f, "ab cd ef|\u2026", 45f, 9)]
    [DataRow("ab cd ef gh", 40f, "ab cd|\u2026", 32.5f, 6)]
    [DataRow("ab cd-ef gh", 42.5f, "ab cd-|\u2026", 37.5f, 6)]
    [DataRow("abcdefgh", 25f, "abc|\u2026", 25f, 3)]
    [DataRow("abcdefgh", 12f, "ab", 10f, 2)]
    public void Ellipsis_FollowsTheLastWordOrCharacterThatLeavesRoom(string text, float width, string expected, float lineWidth, int hidden)
    {
        TextLayout layout = LayOut(s_font, width, 12, s_ellipsis, Paragraphs(null, text));

        Assert.AreEqual(expected, Texts(layout));
        Assert.AreEqual(lineWidth, layout.Lines.Single().Bounds.Width, 1e-3f);
        Assert.AreEqual((0, hidden), (layout.Overflow.FirstHiddenParagraph, layout.Overflow.FirstHiddenOffset));
        Assert.AreEqual(hidden, layout.Lines[0].Length);
        Assert.IsTrue(layout.GlyphRuns.All(static r => r.LineIndex == 0));
    }

    [TestMethod]
    [Requirement("RR-LYT-015")]
    public void Ellipsis_LooksLikeTheFirstHiddenText()
    {
        LayoutRunStyle hidden = Style("Latin", size: 20) with { StyleKey = 7 };
        TextLayout layout = LayOut(s_font, 100, 12, s_ellipsis, Paragraph(null, ("a", Style("Latin"))), Paragraph(null, ("b", hidden)));

        PositionedGlyphRun ellipsis = layout.GlyphRuns[1];
        Assert.AreEqual((20f, 7, 1, 0), (ellipsis.Run.EmSize, ellipsis.Style.StyleKey, ellipsis.Start, ellipsis.Length));
        Assert.AreEqual(5f, ellipsis.Run.Origin.X, 1e-4f);
        Assert.AreEqual(layout.GlyphRuns[0].Run.Origin.Y, ellipsis.Run.Origin.Y);
        Assert.AreEqual(0, layout.HitTest(new PointF(15, 5)).Start);
    }

    [TestMethod]
    [Requirement("RR-LYT-015")]
    public void Ellipsis_StandsAloneOnAnEmptyLine()
    {
        Assert.AreEqual("\u2026", Texts(LayOut(s_font, 100, 12, s_ellipsis, Paragraphs(null, string.Empty, "a"))));
        Assert.AreEqual("a|\u2026", Texts(LayOut(s_font, 100, 12, s_ellipsis, Paragraphs(null, "a", string.Empty))));
    }

    [TestMethod]
    [Requirement("RR-LYT-015")]
    [DataRow(LayoutAlignment.Left, 0f)]
    [DataRow(LayoutAlignment.Center, 3.75f)]
    [DataRow(LayoutAlignment.Right, 7.5f)]
    [DataRow(LayoutAlignment.Justify, 0f)]
    [DataRow(LayoutAlignment.Distributed, 0f)]
    public void LineWithAnEllipsis_IsAlignedButNotJustified(LayoutAlignment alignment, float left)
    {
        TextLayout layout = LayOut(s_font, 40, 12, s_ellipsis, Paragraphs(new LayoutParagraphStyle { Alignment = alignment }, "ab cd ef gh"));

        Assert.AreEqual(new RectangleF(left, 0, 32.5f, 12), layout.Lines[0].Bounds);
    }

    [TestMethod]
    [Requirement("RR-LYT-015")]
    public void Ellipsis_InARightToLeftParagraph_IsAtTheLeft()
    {
        TextLayout layout = LayOut(s_font, 40, 12, s_ellipsis, Paragraphs(new LayoutParagraphStyle { RightToLeft = true, Alignment = LayoutAlignment.Right }, "\u05D0\u05D1", "\u05D0"));

        Assert.AreEqual("\u2026|\u05D0\u05D1", Texts(layout));
        Assert.AreEqual(22f, layout.GlyphRuns[0].Run.Origin.X, 1e-4f);
        Assert.AreEqual(32f, layout.GlyphRuns[1].Run.Origin.X, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-244")]
    [Requirement("FR-LYT-248")]
    [DataRow(LayoutAlignment.Left, 0f)]
    [DataRow(LayoutAlignment.Center, -5f)]
    [DataRow(LayoutAlignment.Right, -10f)]
    public void UnwrappedLines_KeepTheirAlignmentPoint(LayoutAlignment alignment, float left)
    {
        TextLayout layout = LayOut(s_font, 20, 40, NoInsets with { Wrap = false }, Paragraphs(new LayoutParagraphStyle { Alignment = alignment }, "abcdef"));

        Assert.AreEqual(new RectangleF(left, 0, 30, 12), layout.Lines[0].Bounds);
        Assert.AreEqual((false, 0f, 10f, 0), (layout.Overflow.Fits, layout.Overflow.ExcessHeightPt, layout.Overflow.ExcessWidthPt, layout.Overflow.HiddenLineCount));
        Assert.IsNull(layout.Overflow.ClipRectangle);
    }

    [TestMethod]
    [Requirement("RR-LYT-004")]
    [DataRow(LayoutVerticalOverflow.Clip, LayoutHorizontalOverflow.Overflow, LayoutVerticalType.Horizontal, 0f, 0f, 0f, 50f)]
    [DataRow(LayoutVerticalOverflow.Ellipsis, LayoutHorizontalOverflow.Overflow, LayoutVerticalType.Horizontal, 0f, 0f, 0f, 50f)]
    [DataRow(LayoutVerticalOverflow.Overflow, LayoutHorizontalOverflow.Clip, LayoutVerticalType.Horizontal, 0f, 100f, 0f, 0f)]
    [DataRow(LayoutVerticalOverflow.Clip, LayoutHorizontalOverflow.Clip, LayoutVerticalType.Horizontal, 0f, 100f, 0f, 50f)]
    [DataRow(LayoutVerticalOverflow.Clip, LayoutHorizontalOverflow.Overflow, LayoutVerticalType.Vertical, 0f, 100f, 0f, 0f)]
    [DataRow(LayoutVerticalOverflow.Overflow, LayoutHorizontalOverflow.Clip, LayoutVerticalType.Vertical270, 0f, 0f, 0f, 50f)]
    public void ClipRectangle_IsTheTextRectangleOnTheClippedSides(LayoutVerticalOverflow vertical, LayoutHorizontalOverflow horizontal, LayoutVerticalType type, float left, float right, float top, float bottom)
    {
        // The rows give the sides on the shape; two equal ones are not clipped.
        var box = new TextBoxSettings { InsetLeftPt = 10, InsetTopPt = 6, InsetRightPt = 14, InsetBottomPt = 8, VerticalOverflow = vertical, HorizontalOverflow = horizontal, VerticalType = type };
        TextLayout layout = LayOut(s_font, 100, 50, box, Paragraphs(null, "a"));

        RectangleF clip = layout.Overflow.ClipRectangle!.Value;
        var a = Vector2.Transform(new Vector2(clip.Left, clip.Top), layout.FrameTransform);
        var b = Vector2.Transform(new Vector2(clip.Right, clip.Bottom), layout.FrameTransform);
        Check(left, right, Math.Min(a.X, b.X), Math.Max(a.X, b.X));
        Check(top, bottom, Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y));

        static void Check(float from, float to, float low, float high)
        {
            if (from == to)
            {
                Assert.IsLessThan(-50_000f, low);
                Assert.IsGreaterThan(50_000f, high);
                return;
            }

            Assert.AreEqual(from, low, 1e-3f);
            Assert.AreEqual(to, high, 1e-3f);
        }
    }

    private static string Texts(TextLayout layout)
    {
        return string.Join('|', layout.GlyphRuns.Select(static r => r.Run.SourceText));
    }
}
