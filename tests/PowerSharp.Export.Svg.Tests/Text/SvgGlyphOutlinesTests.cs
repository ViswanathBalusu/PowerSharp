// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Text;

/// <summary>
/// Tests of glyph outlines (T29.09.01, FR-SVG-067, FR-SVG-068): one definition per glyph in 1,000 units per em with y down, and the matrices. Glyph 2 of the font is the
/// rectangle from (50, 0) to (450, 700).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgGlyphOutlinesTests
{
    private const string GlyphB = "<rect id=\"gl1\" x=\"50\" y=\"-700\" width=\"400\" height=\"700\" />";

    [TestMethod]
    [Requirement("FR-SVG-067")]
    public void AGlyph_IsDefinedOnce_AndDrawnWithUse()
    {
        string svg = SvgTextScene.Emit(
            [SvgTextScene.Run(SvgTextScene.Face(), "B B", [2, 5, 2]), SvgTextScene.Run(SvgTextScene.Face(), "B", [2])],
            mode: SvgTextMode.Outlines);

        // 20 points of 1,000 units are 0.02; the space draws nothing.
        Assert.AreEqual(
            "<defs>" + GlyphB + "</defs>"
            + "<g fill=\"#000000\"><use xlink:href=\"#gl1\" transform=\"matrix(0.02 0 0 0.02 100 50)\" /><use xlink:href=\"#gl1\" transform=\"matrix(0.02 0 0 0.02 120 50)\" /></g>"
            + "<g fill=\"#000000\"><use xlink:href=\"#gl1\" transform=\"matrix(0.02 0 0 0.02 100 50)\" /></g>",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-067")]
    public void TheMatrix_HoldsTheSizeTheSkewAndThePosition()
    {
        // A glyph matrix in em units with y up: size 20 and a skew of 0.5.
        Matrix3x2 use = SvgGlyphOutlines.UseMatrix(new Matrix3x2(20f, 0f, 10f, -20f, 7f, 8f));

        // The top of an em, (0, 1) with y up, is (0, -1000) in the definition; both go to (17, -12).
        Assert.AreEqual(new Vector2(17f, -12f), Vector2.Transform(new Vector2(0f, -1000f), use));
        Assert.AreEqual(new Vector2(27f, 8f), Vector2.Transform(new Vector2(1000f, 0f), use));
    }

    [TestMethod]
    [Requirement("FR-SVG-067")]
    public void AStrokedRun_IsOnePathWithBothPaints()
    {
        string svg = SvgTextScene.Emit(
            [SvgTextScene.Run(SvgTextScene.Face(), "BB", [2, 2])],
            mode: SvgTextMode.Outlines,
            draw: static (DisplayListBuilder builder, GlyphRunId run, PaintId paint) => builder.DrawGlyphRun(run, paint, builder.AddStroke(new Graphics.Paths.StrokeStyle(1f)), paint));

        // A width of 400 units is 8 points: the first letter spans 101 to 109 and the second 111 to 119.
        Assert.DoesNotContain("<use", svg);
        Assert.Contains("M101 50", svg);
        Assert.Contains("M111 50", svg);
        Assert.Contains("stroke-width=\"1\"", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-068")]
    public void WithAccessibility_TheTextLiesInvisiblyOverTheOutlines()
    {
        string svg = SvgTextScene.Emit([SvgTextScene.Run(SvgTextScene.Face(), "BB", [2, 2])], mode: SvgTextMode.Outlines, accessibility: true);

        Assert.EndsWith(
            "</g><text x=\"100\" y=\"50\" font-family=\"sans-serif\" font-size=\"20\" fill-opacity=\"0\" textLength=\"20\" lengthAdjust=\"spacingAndGlyphs\" xml:space=\"preserve\">BB</text>",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-067")]
    public void AGradientFill_KeepsTheSpaceOfTheRun()
    {
        // userSpaceOnUse gradients are in the space of the element that they fill, so the run is one path and not scaled uses.
        string svg = SvgTextScene.Emit(
            [SvgTextScene.Run(SvgTextScene.Face(), "B", [2])],
            mode: SvgTextMode.Outlines,
            draw: static (DisplayListBuilder builder, GlyphRunId run, PaintId paint) => builder.DrawGlyphRun(
                run,
                builder.AddPaint(new LinearGradientPaint(new PointF(100f, 0f), new PointF(120f, 0f), GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))])))));

        Assert.Contains("<rect x=\"101\" y=\"36\" width=\"8\" height=\"14\" fill=\"url(#lg1)\" />", svg);
    }
}
