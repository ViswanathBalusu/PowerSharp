// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// The size that text needs in a shape that follows it (T12.10.03, FR-LYT-264). The rules were measured in PowerPoint 16.0 build 20625. Letters are 5 pt
/// wide and lines 12 pt high; the insets are 10, 6, 14 and 8 pt.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ShapeAutofitTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("abcdefgh", 500), (" ", 250));
    private static readonly TextBoxSettings s_box = new() { InsetLeftPt = 10, InsetTopPt = 6, InsetRightPt = 14, InsetBottomPt = 8, Autofit = new LayoutAutofit(LayoutAutofitKind.Shape, 0.5f) };

    [TestMethod]
    [Requirement("FR-LYT-264")]
    [DataRow(200f)]
    [DataRow(20f)]
    public void WrappedText_GivesTheHeight(float height)
    {
        TextLayout layout = LayOut(s_font, 100, height, s_box, Paragraphs(null, "a", "b"));

        Assert.AreEqual(new AutofitResult(LayoutAutofitKind.Shape, 1, 0) { RequiredHeightPt = 38 }, layout.Autofit);
        Assert.AreEqual(10f, layout.GlyphRuns[0].Run.EmSize);
    }

    [TestMethod]
    [Requirement("FR-LYT-264")]
    [DataRow(LayoutAlignment.Left, 0f)]
    [DataRow(LayoutAlignment.Center, 0.5f)]
    [DataRow(LayoutAlignment.Right, 1f)]
    [DataRow(LayoutAlignment.Justify, 0.5f)]
    public void UnwrappedText_GivesTheWidthToo(LayoutAlignment alignment, float fixedX)
    {
        // 20 pt of text, 8 pt of margins and 24 pt of insets.
        var style = new LayoutParagraphStyle { Alignment = alignment, MarginLeftPt = 5, MarginRightPt = 3 };
        TextLayout layout = LayOut(s_font, 30, 20, s_box with { Wrap = false }, [.. Paragraphs(style, "abcd"), .. Paragraphs(null, "ab")]);

        Assert.AreEqual((52f, 38f), (layout.Autofit!.RequiredWidthPt, layout.Autofit.RequiredHeightPt));
        Assert.AreEqual(new PointF(fixedX, 0), layout.Autofit.FixedPoint);
    }

    [TestMethod]
    [Requirement("FR-LYT-264")]
    [DataRow(LayoutVerticalType.Horizontal, LayoutAnchor.Top, 0f, 0f)]
    [DataRow(LayoutVerticalType.Horizontal, LayoutAnchor.Center, 0f, 0.5f)]
    [DataRow(LayoutVerticalType.Horizontal, LayoutAnchor.Bottom, 0f, 1f)]
    [DataRow(LayoutVerticalType.Horizontal, LayoutAnchor.Justified, 0f, 1f)]
    [DataRow(LayoutVerticalType.Vertical, LayoutAnchor.Top, 1f, 0f)]
    [DataRow(LayoutVerticalType.Vertical, LayoutAnchor.Bottom, 0f, 0f)]
    [DataRow(LayoutVerticalType.Vertical270, LayoutAnchor.Top, 0f, 1f)]
    [DataRow(LayoutVerticalType.Vertical270, LayoutAnchor.Bottom, 1f, 1f)]
    [DataRow(LayoutVerticalType.MongolianVertical, LayoutAnchor.Top, 0f, 0f)]
    public void TheSideOfTheAnchor_Stays(LayoutVerticalType type, LayoutAnchor anchor, float x, float y)
    {
        TextLayout layout = LayOut(s_font, 100, 100, s_box with { VerticalType = type, Anchor = anchor }, Paragraphs(null, "a", "b"));

        Assert.AreEqual(new PointF(x, y), layout.Autofit!.FixedPoint);
    }

    [TestMethod]
    [Requirement("FR-LYT-264")]
    public void VerticalText_GivesTheWidth()
    {
        TextLayout wrapped = LayOut(s_font, 100, 100, s_box with { VerticalType = LayoutVerticalType.Vertical }, Paragraphs(null, "a", "b"));
        TextLayout unwrapped = LayOut(s_font, 100, 100, s_box with { VerticalType = LayoutVerticalType.Vertical, Wrap = false }, Paragraphs(null, "abcd"));
        TextLayout upright = LayOut(s_font, 100, 100, s_box with { Upright = true, ShapeRotationDegrees = 90 }, Paragraphs(null, "a", "b"));

        Assert.AreEqual((48f, null), (wrapped.Autofit!.RequiredWidthPt, wrapped.Autofit.RequiredHeightPt));
        Assert.AreEqual((36f, 34f), (unwrapped.Autofit!.RequiredWidthPt, unwrapped.Autofit.RequiredHeightPt));
        Assert.AreEqual((38f, null), (upright.Autofit!.RequiredWidthPt, upright.Autofit.RequiredHeightPt));
    }

    [TestMethod]
    [Requirement("FR-LYT-264")]
    public void ColumnsAndEmptyBodies_NeedTheirLines()
    {
        Assert.AreEqual(38f, LayOut(s_font, 100, 100, s_box with { ColumnCount = 2 }, Paragraphs(null, "a", "b", "c")).Autofit!.RequiredHeightPt!.Value, 0.01f);
        Assert.AreEqual(26f, LayOut(s_font, 100, 100, s_box, Paragraphs(null, string.Empty)).Autofit!.RequiredHeightPt);
        Assert.AreEqual(14f, LayOut(s_font, 100, 100, s_box).Autofit!.RequiredHeightPt);
    }
}
