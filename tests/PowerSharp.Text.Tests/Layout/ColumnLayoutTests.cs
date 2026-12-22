// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// Columns (T12.09.03, FR-LYT-245). The rules were measured in PowerPoint 16.0 build 20625. Two columns of 45 pt with 10 pt between them; lines are
/// 12 pt high, letters 5 pt wide.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColumnLayoutTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("abcdefghijklmn", 500), (" ", 250));
    private static readonly TextBoxSettings s_two = NoInsets with { ColumnCount = 2, ColumnSpacingPt = 10 };

    [TestMethod]
    [Requirement("FR-LYT-245")]
    [DataRow(false, 0f, 55f)]
    [DataRow(true, 55f, 0f)]
    public void Lines_FillOneColumnAfterTheOther(bool rightToLeft, float first, float second)
    {
        TextLayout layout = LayOut(s_font, 100, 40, s_two with { RightToLeftColumns = rightToLeft }, Lines(5));

        Assert.AreEqual($"{first},0 {first},12 {first},24 {second},0 {second},12", Places(layout));
        CollectionAssert.AreEqual(new[] { new LayoutColumn(0, 3, new RectangleF(first, 0, 45, 40)), new LayoutColumn(3, 2, new RectangleF(second, 0, 45, 40)) }, layout.Columns.ToArray());
        Assert.IsTrue(layout.Overflow.Fits);
        Assert.AreEqual(second, layout.GlyphRuns[3].Run.Origin.X, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-245")]
    [DataRow(LayoutAnchor.Center, 2f)]
    [DataRow(LayoutAnchor.Bottom, 4f)]
    public void TheTallestColumn_IsAnchored(LayoutAnchor anchor, float top)
    {
        TextLayout layout = LayOut(s_font, 100, 40, s_two with { Anchor = anchor }, Lines(4));

        CollectionAssert.AreEqual(new[] { top, top + 12, top + 24, top }, layout.Lines.Select(static l => l.Bounds.Y).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-245")]
    [DataRow(14, 40f, 7, 7, 44f)]
    [DataRow(3, 12f, 2, 1, 12f)]
    [DataRow(7, 5f, 4, 3, 43f)]
    public void TextThatIsTooLong_IsBalanced(int lines, float height, int first, int second, float excess)
    {
        TextLayout layout = LayOut(s_font, 100, height, s_two, Lines(lines));

        CollectionAssert.AreEqual(new[] { first, second }, layout.Columns.Select(static c => c.LineCount).ToArray());
        Assert.AreEqual(excess, layout.Overflow.ExcessHeightPt, 0.01f);
        Assert.IsFalse(layout.Overflow.Fits);
    }

    [TestMethod]
    [Requirement("FR-LYT-245")]
    [Requirement("FR-LYT-243")]
    [DataRow(LayoutVerticalOverflow.Clip)]
    [DataRow(LayoutVerticalOverflow.Ellipsis)]
    public void TextThatIsTooLong_IsNotBalancedWhenItIsCut(LayoutVerticalOverflow mode)
    {
        TextLayout layout = LayOut(s_font, 100, 40, s_two with { VerticalOverflow = mode }, Lines(14));

        Assert.AreEqual("3 3", string.Join(' ', layout.Columns.Select(static c => c.LineCount)));
        Assert.AreEqual((8, 6, 44), (layout.Overflow.HiddenLineCount, layout.Overflow.FirstHiddenParagraph, (int)Math.Round(layout.Overflow.ExcessHeightPt)));
    }

    [TestMethod]
    [Requirement("FR-LYT-245")]
    public void AColumn_StartsWithoutTheSpaceBeforeAndEndsWithoutTheSpaceAfter()
    {
        // 12 pt lines with 10 pt before and 5 pt after: the second line ends at 39 pt, and its space after does not count.
        var style = new LayoutParagraphStyle { SpaceBefore = new LayoutSpacing(IsPoints: true, 10), SpaceAfter = new LayoutSpacing(IsPoints: true, 5) };
        TextLayout layout = LayOut(s_font, 100, 40, s_two with { Anchor = LayoutAnchor.Bottom }, Lines(3, style));

        Assert.AreEqual("0,1 0,28 55,1", Places(layout));
    }

    [TestMethod]
    [Requirement("FR-LYT-245")]
    public void AParagraph_ContinuesInTheNextColumn()
    {
        TextLayout layout = LayOut(s_font, 50, 12, NoInsets with { ColumnCount = 2, ColumnSpacingPt = 10, Wrap = false }, Paragraphs(null, "abc abc"));

        // Columns wrap even when the body does not.
        Assert.AreEqual("0,0 30,0", Places(layout));
        Assert.AreEqual((0, 4), (layout.Lines[1].ParagraphIndex, layout.Lines[1].Start));
    }

    [TestMethod]
    [Requirement("FR-LYT-245")]
    public void SpacingWithoutRoomForColumns_SpreadsThemOverTheArea()
    {
        TextLayout layout = LayOut(s_font, 20, 12, NoInsets with { ColumnCount = 3, ColumnSpacingPt = 30 }, Lines(3));

        Assert.AreEqual("0,0 10,0 20,0", Places(layout));
        Assert.IsTrue(layout.Columns.All(static c => c.Bounds.Width == 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-242")]
    public void AnchorCenter_HasNoEffect()
    {
        Assert.AreEqual("0,0 0,12", Places(LayOut(s_font, 100, 40, s_two with { AnchorCenter = true }, Lines(2))));
    }

    [TestMethod]
    [Requirement("FR-LYT-245")]
    [DataRow(1f, 13f, 1)]
    [DataRow(60f, 13f, 4)]
    [DataRow(48f, 1f, 0)]
    [DataRow(53f, 30f, 4)]
    public void HitTest_LooksInTheNearestColumn(float x, float y, int line)
    {
        TextLayout layout = LayOut(s_font, 100, 40, s_two, Lines(5));

        Assert.AreEqual(line, layout.HitTest(new PointF(x, y)).LineIndex);
    }

    private static LayoutParagraph[] Lines(int count, LayoutParagraphStyle? style = null)
    {
        return Paragraphs(style, [.. "abcdefghijklmn"[..count].Select(static c => c.ToString())]);
    }

    private static string Places(TextLayout layout)
    {
        return string.Join(' ', layout.Lines.Select(static l => FormattableString.Invariant($"{l.Bounds.X},{MathF.Round(l.Bounds.Y, 3)}")));
    }
}
