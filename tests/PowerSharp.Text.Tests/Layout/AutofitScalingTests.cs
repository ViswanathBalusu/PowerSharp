// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// Declared <c>normAutofit</c> values (T12.10.01, FR-LYT-260, FR-LYT-263). The values were measured in PowerPoint 16.0 build 20625 with Arial; line
/// heights do not depend on the font.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AutofitScalingTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("abcd-", 500), (" ", 250));

    [TestMethod]
    [Requirement("FR-LYT-263")]
    [DataRow(20f, 0.625f, 13f)]
    [DataRow(20f, 0.925f, 19f)]
    [DataRow(20f, 0.775f, 16f)]
    [DataRow(20f, 0.87f, 17f)]
    [DataRow(11f, 0.625f, 7f)]
    [DataRow(11f, 0.925f, 10f)]
    [DataRow(11f, 0.775f, 9f)]
    [DataRow(10.5f, 0.625f, 7f)]
    [DataRow(18.5f, 0.625f, 12f)]
    [DataRow(44f, 0.625f, 28f)]
    [DataRow(6.4f, 0.625f, 4f)]
    [DataRow(3f, 0.625f, 2f)]
    [DataRow(5f, 0.25f, 1f)]
    [DataRow(1f, 0.25f, 1f)]
    [DataRow(10.5f, 1f, 10.5f)]
    [DataRow(6.4f, 1f, 6.4f)]
    public void Sizes_AreRoundedToWholePoints(float size, float scale, float expected)
    {
        Assert.AreEqual(expected, AutofitScaling.ScaleSize(size, scale));
    }

    [TestMethod]
    [Requirement("FR-LYT-260")]
    [DataRow(20f, 0.625f, 0.2f, 10.92f, 20.92f)]
    [DataRow(20f, 0.925f, 0.1f, 18.24f, 28.24f)]
    [DataRow(20f, 0.775f, 0f, 17.28f, 27.28f)]
    [DataRow(11f, 0.625f, 0.2f, 5.88f, 15.88f)]
    [DataRow(20f, 1f, 0.2f, 16.8f, 26.8f)]
    public void PercentageSpacingIsReduced_AndPointsBeforeAParagraphStay(float size, float scale, float reduction, float first, float second)
    {
        // 90 % line spacing and 10 pt before each paragraph. The distance of the second line has the 10 pt.
        var style = new LayoutParagraphStyle { LineSpacing = new LayoutSpacing(IsPoints: false, 0.9f), SpaceBefore = new LayoutSpacing(IsPoints: true, 10) };
        TextLayout layout = Layout(new LayoutAutofit(LayoutAutofitKind.Normal, scale, reduction), Paragraph(style, ("a", Style("Latin", size: size))), Paragraph(style, ("b", Style("Latin", size: size))));

        Assert.AreEqual(first, layout.Lines[0].Bounds.Height, 1e-3f);
        Assert.AreEqual(second, layout.Lines[1].Bounds.Bottom - layout.Lines[0].Bounds.Bottom, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-260")]
    public void PointLineSpacingStays_AndPercentagesAfterAParagraphFollowTheSize()
    {
        // 30 pt exact and 50 % after: 30 + 0.5 x 1.2 x 13.
        var style = new LayoutParagraphStyle { LineSpacing = new LayoutSpacing(IsPoints: true, 30), SpaceAfter = new LayoutSpacing(IsPoints: false, 0.5f) };
        TextLayout layout = Layout(new LayoutAutofit(LayoutAutofitKind.Normal, 0.625f, 0.2f), Paragraph(style, ("a", Style("Latin", size: 20))), Paragraph(style, ("b", Style("Latin", size: 20))));

        Assert.AreEqual(37.8f, layout.Lines[1].Bounds.Y, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-260")]
    public void SpacingBelowOnePercent_StaysAtOnePercent()
    {
        var style = new LayoutParagraphStyle { LineSpacing = new LayoutSpacing(IsPoints: false, 0.15f) };
        TextLayout layout = Layout(new LayoutAutofit(LayoutAutofitKind.Normal, 0.625f, 0.2f), Paragraph(style, ("a", Style("Latin", size: 20))));

        Assert.AreEqual(0.156f, layout.Lines[0].Bounds.Height, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-260")]
    public void IndentsTabsAndCharacterSpacing_Stay()
    {
        var style = new LayoutParagraphStyle { MarginLeftPt = 40, IndentPt = -20, DefaultTabSizePt = 72 };
        LayoutParagraph paragraph = Paragraph(style, ("ab\tc", Style("Latin", size: 20) with { SpacingPt = 6 })) with { Bullet = new LayoutBullet { Kind = LayoutBulletKind.Text, Text = "-", Style = Style("Latin", size: 20) } };
        TextLayout layout = Layout(new LayoutAutofit(LayoutAutofitKind.Normal, 0.625f, 0.2f), paragraph);

        // The letters are 6.5 pt wide at 13 pt, and each has 6 pt behind it. The tab stands at 72 pt.
        Assert.AreEqual(20f, layout.Bullets.Single().GlyphRuns.Single().Run.Origin.X, 1e-4f);
        Assert.AreEqual(13f, layout.Bullets.Single().GlyphRuns.Single().Run.EmSize);
        Assert.AreEqual(40f, layout.GlyphRuns[0].Run.Origin.X, 1e-4f);
        Assert.AreEqual(12.5f, layout.GlyphRuns[0].Run.Positions.Advances[0], 1e-4f);
        Assert.AreEqual(72f, layout.GlyphRuns[^1].Run.Origin.X, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-260")]
    public void OtherKindsAndBrokenValues_AreHandled()
    {
        Assert.AreEqual((1f, 0f), AutofitScaling.GetEffective(new LayoutAutofit(LayoutAutofitKind.Shape, 0.5f, 0.2f)));
        Assert.AreEqual((1f, 0f), AutofitScaling.GetEffective(new LayoutAutofit(LayoutAutofitKind.Normal, float.NaN, float.NaN)));
        Assert.AreEqual((0.01f, 1f), AutofitScaling.GetEffective(new LayoutAutofit(LayoutAutofitKind.Normal, -3, 7)));
        Assert.AreEqual((1f, 0f), AutofitScaling.GetEffective(new LayoutAutofit(LayoutAutofitKind.Normal, 4, -1)));
    }

    private static TextLayout Layout(LayoutAutofit autofit, params LayoutParagraph[] paragraphs)
    {
        using FontProvider provider = Provider(s_font);
        var box = new TextBoxSettings { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0, Autofit = autofit };
        return TextLayoutEngine.Layout(new TextLayoutInput { TextRectangle = new SizeF(300, 200), Box = box, Paragraphs = paragraphs }, provider);
    }
}
