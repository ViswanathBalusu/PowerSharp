// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// Line metrics and paragraph spacing (T12.05.06, FR-LYT-200, FR-LYT-201, FR-LYT-205, FR-LYT-208, FR-LYT-209). The expected values of the
/// PowerPoint profile were measured in PowerPoint 16.0 build 20625 (Windows, Office Home and Business 2019) in boxes without insets, at
/// 40 pt unless a case says more: baselines are the bottoms of an H in a render at 4 pixels per point (error 0.125 pt, and up to 0.2 pt
/// where the edge is not sharp), heights come from the object model and are exact to 0.005 pt. The metrics of the fonts are the
/// published ones of their tables, as fractions of the em.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LineMetricsTests
{
    private const double Render = 0.26;
    private const double Model = 0.011;

    private static readonly LayoutCompatibility s_powerPoint = LayoutCompatibility.PowerPoint;

    // ------------------------------------------------------------------ one font

    [TestMethod]
    [Requirement("FR-LYT-200")]
    [DataRow("Arial", 39.0)]
    [DataRow("Calibri", 37.5)]
    [DataRow("Cambria", 39.0)]
    [DataRow("Times New Roman", 38.75)]
    [DataRow("Segoe UI", 39.0)]
    [DataRow("Georgia", 38.75)]
    [DataRow("Consolas", 37.75)]
    [DataRow("Courier New", 35.25)]
    public void SingleSpacing_IsTwelveTenthsOfTheSize_ForEveryFont(string font, double baseline)
    {
        LineMetrics line = Compute(1, LayoutFontAlignment.Auto, Font(font, 40));

        Assert.AreEqual(48, line.HeightPt, 1e-9);
        Assert.AreEqual(baseline, line.BaselinePt, Render);
        Assert.AreEqual(48, line.BottomPt, 1e-9);
    }

    [TestMethod]
    [Requirement("FR-LYT-200")]
    [DataRow("Arial", 0.6, 28.8, 21.5, 30.705)]
    [DataRow("Arial", 0.7, 33.6, 25.25, 34.305)]
    [DataRow("Arial", 0.8, 38.4, 29.25, 38.4)]
    [DataRow("Arial", 0.9, 43.2, 34.0, 43.2)]
    [DataRow("Arial", 1.02, 48.96, 36.75, 45.825)]
    [DataRow("Arial", 1.1, 52.8, 39.5, 48.705)]
    [DataRow("Arial", 1.5, 72.0, 54.0, 63.105)]
    [DataRow("Arial", 3.0, 144.0, 108.0, 117.105)]
    [DataRow("Calibri", 0.7, 33.6, 25.25, 35.76)]
    [DataRow("Calibri", 1.5, 72.0, 54.0, 64.56)]
    [DataRow("Courier New", 0.85, 40.8, 30.0, 42.6)]
    [DataRow("Courier New", 0.95, 45.6, 33.5, 46.2)]
    [DataRow("Courier New", 1.02, 48.96, 36.25, 48.96)]
    [DataRow("Courier New", 1.06, 50.88, 38.25, 50.88)]
    [DataRow("Courier New", 1.07, 51.36, 37.75, 50.52)]
    [DataRow("Courier New", 1.5, 72.0, 53.25, 66.0)]
    [DataRow("Javanese Text", 1.5, 72.0, 50.5, 72.0)]
    [DataRow("Javanese Text", 3.0, 144.0, 98.5, 120.0)]
    public void PercentageSpacing_PutsThreeQuartersAboveTheBaseline(string font, double percent, double height, double baseline, double bottom)
    {
        LineMetrics line = Compute(percent, LayoutFontAlignment.Auto, Font(font, 40));

        Assert.AreEqual(height, line.HeightPt, 1e-5);
        Assert.AreEqual(baseline, line.BaselinePt, Render);
        Assert.AreEqual(bottom, line.BottomPt, Model);
        Assert.AreEqual(48, line.SingleHeightPt, 1e-9);
    }

    [TestMethod]
    [Requirement("FR-LYT-200")]
    [DataRow("Arial", 12, 18.105)]
    [DataRow("Arial", 24, 27.105)]
    [DataRow("Arial", 40, 40.0)]
    [DataRow("Arial", 72, 63.105)]
    [DataRow("Calibri", 24, 28.56)]
    [DataRow("Calibri", 40, 40.56)]
    [DataRow("Calibri", 48, 48.0)]
    public void ExactSpacing_FollowsTheSameRule(string font, double points, double bottom)
    {
        LineSegmentMetrics[] segments = [Font(font, 40)];

        var line = LineMetrics.Compute(segments, new LayoutSpacing(IsPoints: true, (float)points), 0.2f, LayoutFontAlignment.Auto, s_powerPoint);

        Assert.AreEqual(points, line.HeightPt, 1e-9);
        Assert.AreEqual(bottom, line.BottomPt, Model);
    }

    [TestMethod]
    [Requirement("FR-LYT-200")]
    public void AutofitReduction_LowersPercentagesOnly()
    {
        LineSegmentMetrics[] segments = [Font("Arial", 40)];

        Assert.AreEqual(38.4, LineMetrics.Compute(segments, new LayoutSpacing(false, 1), 0.2f, LayoutFontAlignment.Auto, s_powerPoint).HeightPt, 1e-5);
        Assert.AreEqual(0.48, LineMetrics.Compute(segments, new LayoutSpacing(false, 0.1f), 0.2f, LayoutFontAlignment.Auto, s_powerPoint).HeightPt, 1e-5);
    }

    // ------------------------------------------------------------------ several fonts and sizes

    [TestMethod]
    [Requirement("FR-LYT-205")]
    [DataRow("Arial", 40, "Arial", 20, 39.0, 63.105)]
    [DataRow("Calibri", 40, "Verdana", 40, 38.0, 64.085)]
    [DataRow("Calibri", 40, "Verdana", 30, 37.5, 64.56)]
    [DataRow("Arial", 40, "Courier New", 40, 36.25, 65.835)]
    [DataRow("Verdana", 40, "Courier New", 20, 39.75, 62.295)]
    [DataRow("Arial", 20, "Courier New", 40, 35.25, 66.0)]
    public void MixedText_SharesTheHeightOfTheLargestSize(string first, double firstSize, string second, double secondSize, double baseline, double bottomAt150)
    {
        LineSegmentMetrics[] segments = [Font(first, firstSize), Font(second, secondSize)];

        LineMetrics single = Compute(1, LayoutFontAlignment.Auto, segments);
        LineMetrics wide = Compute(1.5, LayoutFontAlignment.Auto, segments);

        Assert.AreEqual(48, single.HeightPt, 1e-9);
        Assert.AreEqual(baseline, single.BaselinePt, Render);
        Assert.AreEqual(bottomAt150, wide.BottomPt, Model);
    }

    [TestMethod]
    [Requirement("FR-LYT-205")]
    [DataRow(LayoutFontAlignment.Baseline, "Arial", 1.0, 39.0, 39.0, 48.0)]
    [DataRow(LayoutFontAlignment.Top, "Arial", 1.0, 36.25, 18.0, 48.0)]
    [DataRow(LayoutFontAlignment.Top, "Arial", 0.8, 29.0, 10.75, 40.8)]
    [DataRow(LayoutFontAlignment.Top, "Arial", 3.0, 132.25, 114.0, 144.0)]
    [DataRow(LayoutFontAlignment.Top, "Courier New", 1.5, 57.25, 40.75, 72.0)]
    [DataRow(LayoutFontAlignment.Center, "Arial", 1.0, 37.75, 31.0, 48.0)]
    [DataRow(LayoutFontAlignment.Center, "Arial", 0.6, 23.25, 16.5, 33.6)]
    [DataRow(LayoutFontAlignment.Center, "Arial", 1.5, 61.75, 55.0, 72.0)]
    [DataRow(LayoutFontAlignment.Center, "Arial", 3.0, 109.75, 103.0, 120.0)]
    [DataRow(LayoutFontAlignment.Bottom, "Arial", 1.0, 39.25, 41.5, 48.0)]
    [DataRow(LayoutFontAlignment.Bottom, "Arial", 0.6, 20.0, 22.25, 28.8)]
    [DataRow(LayoutFontAlignment.Bottom, "Arial", 3.0, 103.75, 106.0, 112.58)]
    [DataRow(LayoutFontAlignment.Bottom, "Courier New", 1.2, 37.25, 40.25, 49.6)]
    public void FontAlignment_AlignsTopsCentresAndDescents(LayoutFontAlignment alignment, string font, double percent, double large, double small, double bottom)
    {
        LineSegmentMetrics[] segments = [Font(font, 40), Font(font, 20)];

        LineMetrics line = Compute(percent, alignment, segments);

        Assert.AreEqual(large, line.BaselinePt + LineMetrics.GetBaselineOffset(segments[0], alignment, s_powerPoint), Render);
        Assert.AreEqual(small, line.BaselinePt + LineMetrics.GetBaselineOffset(segments[1], alignment, s_powerPoint), Render);
        Assert.AreEqual(bottom, line.BottomPt, 0.05);
    }

    [TestMethod]
    [Requirement("FR-LYT-207")]
    public void InlineObject_MakesRoomForItself()
    {
        LineMetrics line = Compute(1, LayoutFontAlignment.Auto, Font("Arial", 40), new LineSegmentMetrics(0, 60, 5));

        Assert.AreEqual(60, line.BaselinePt, 1e-9);
        Assert.AreEqual(60 + 9.105, line.HeightPt, Model);
    }

    [TestMethod]
    [Requirement("FR-LYT-208")]
    public void EndMark_CountsWithItsFontAtTheSizeOfTheText()
    {
        LineSegmentMetrics[] text = [Font("Courier New", 40)];

        // Measured: the break in Arial at 10, 40 or 80 pt moves the baseline from 35.25 pt to 36.25 pt, and the line stays 48 pt high.
        foreach (double size in new[] { 10.0, 40, 80 })
        {
            var line = LineMetrics.Compute(text, new LayoutSpacing(false, 1), 0, LayoutFontAlignment.Auto, s_powerPoint, Font("Arial", size));

            Assert.AreEqual(48, line.HeightPt, 1e-9);
            Assert.AreEqual(36.25, line.BaselinePt, Render);
        }
    }

    // ------------------------------------------------------------------ the typographic profile

    [TestMethod]
    [Requirement("FR-LYT-200")]
    public void TypographicProfile_UsesTheMetricsOfTheFonts()
    {
        // An ascent of 0.8 em and a descent of 0.2 em.
        LineSegmentMetrics[] segments = [new LineSegmentMetrics(10, 8, 2), new LineSegmentMetrics(20, 16, 4)];
        LayoutCompatibility profile = LayoutCompatibility.Typographic;

        var single = LineMetrics.Compute(segments, new LayoutSpacing(false, 1), 0, LayoutFontAlignment.Auto, profile);
        var wide = LineMetrics.Compute(segments, new LayoutSpacing(false, 1.5f), 0, LayoutFontAlignment.Auto, profile);
        var narrow = LineMetrics.Compute(segments, new LayoutSpacing(false, 0.7f), 0, LayoutFontAlignment.Auto, profile);
        var exact = LineMetrics.Compute(segments, new LayoutSpacing(true, 30), 0, LayoutFontAlignment.Auto, profile);
        var bottom = LineMetrics.Compute(segments, new LayoutSpacing(false, 1), 0, LayoutFontAlignment.Bottom, profile);

        Assert.AreEqual((20.0, 16.0), (single.HeightPt, single.BaselinePt));
        Assert.AreEqual((30.0, 26.0), (wide.HeightPt, wide.BaselinePt));
        Assert.AreEqual(14, narrow.HeightPt, 1e-5);
        Assert.AreEqual(10, narrow.BaselinePt, 1e-5);
        Assert.AreEqual((30.0, 26.0), (exact.HeightPt, exact.BaselinePt));
        Assert.AreEqual(18, bottom.BaselinePt + LineMetrics.GetBaselineOffset(segments[0], LayoutFontAlignment.Bottom, profile), 1e-9);
    }

    [TestMethod]
    [Requirement("FR-LYT-205")]
    public void BaseTable_MovesTheRomanBaselineOfTheScriptToTheLine_InTheTypographicProfile()
    {
        // The horizontal axis has the baselines ideo and romn; Han stands on ideo at 0 and has romn at 120 of 1000 units.
        byte[] table = new FontTableWriter()
            .U16(1).U16(0).U16(8).U16(0)
            .U16(4).U16(14)
            .U16(2).Tag("ideo").Tag("romn")
            .U16(1).Tag("hani").U16(8)
            .U16(6).U16(0).U16(0)
            .U16(0).U16(2).U16(8).U16(12)
            .U16(1).S16(0)
            .U16(1).S16(120)
            .ToArray();
        using FontProvider provider = Provider(LayoutTestFonts.Font("Wide", [("BASE", table)], ("\u6F22", 1000)));
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(Paragraph(null, ("\u6F22", Style("Wide"))));

        Assert.AreEqual(1.2, LineMetrics.GetScriptBaselineOffset(paragraph.Items[0], 1, LayoutCompatibility.Typographic), 1e-6);
        Assert.AreEqual(0, LineMetrics.GetScriptBaselineOffset(paragraph.Items[0], 1, s_powerPoint), 1e-9);
    }

    // ------------------------------------------------------------------ items

    [TestMethod]
    [Requirement("FR-LYT-208")]
    [Requirement("FR-LYT-209")]
    public void BreaksAndParagraphMarks_HaveTheMetricsOfTheirStyle()
    {
        using FontProvider provider = Provider(LayoutTestFonts.Font("Latin", null, ("ab", 500)));
        LayoutParagraph source = Paragraph(null, ("a", Style("Latin")), ("\v", Style("Latin", size: 30))) with { EndStyle = Style("Latin", size: 60) };
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(source);

        Assert.AreEqual(36, Compute(1, LayoutFontAlignment.Auto, LineSegmentMetrics.Get(paragraph.Items[1], 1)).HeightPt, 1e-5);
        Assert.AreEqual(72, Compute(1, LayoutFontAlignment.Auto, LineSegmentMetrics.Get(paragraph.EndItem, 1)).HeightPt, 1e-5);
        Assert.AreEqual(36, Compute(1, LayoutFontAlignment.Auto, LineSegmentMetrics.Get(paragraph.EndItem, 0.5f)).HeightPt, 1e-5);
    }

    [TestMethod]
    [Requirement("FR-LYT-200")]
    [DataRow(0.3f, 32)]
    [DataRow(-0.25f, 32)]
    [DataRow(0f, 48)]
    public void SuperscriptAndSubscript_CountWithTheirSmallSize_SmallCapitalsWithTheFullOne(float shift, double expected)
    {
        // Measured at 40 pt: 32 pt for superscript and subscript, whatever the shift is, and 1.2 times the font size for small capitals.
        using FontProvider provider = Provider(LayoutTestFonts.Font("Latin", null, ("abAB", 500)));
        LayoutRunStyle style = Style("Latin", size: 40) with { BaselineShift = shift, Caps = LayoutCaps.Small };
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(Paragraph(null, ("a", style)));

        Assert.AreEqual(expected, Compute(1, LayoutFontAlignment.Auto, LineSegmentMetrics.Get(paragraph.Items[0], 1)).HeightPt, 1e-5);
    }

    [TestMethod]
    [Requirement("FR-LYT-200")]
    public void ParagraphMark_CountsWithTheSizeOfTheTextBeforeItsReduction()
    {
        // Measured: a line of superscript at 20 pt is 16 pt high, with a paragraph mark that is not superscript 24 pt.
        LineSegmentMetrics text = Font("Arial", 20) with { Reduction = 2.0 / 3 };

        Assert.AreEqual(16, LineMetrics.Compute([text], new LayoutSpacing(false, 1), 0, LayoutFontAlignment.Auto, s_powerPoint, text).HeightPt, 1e-5);
        Assert.AreEqual(24, LineMetrics.Compute([text], new LayoutSpacing(false, 1), 0, LayoutFontAlignment.Auto, s_powerPoint, Font("Arial", 20)).HeightPt, 1e-5);
    }

    [TestMethod]
    [Requirement("FR-LYT-200")]
    public void FaceMetrics_ComeFromOs2()
    {
        using FontProvider provider = Provider(LayoutTestFonts.Font("Latin", null, ("a", 500)));
        FontFace face = Itemizer(provider).Itemize(Paragraph(null, ("a", Style("Latin")))).Items[0].Face!;

        // The OS/2 table of the test font has a Windows ascent of 1900 and a descent of 450 units, the em is 1000.
        Assert.AreEqual(new FaceLineMetrics(1.9, 0.45), FaceLineMetrics.Get(face));
    }

    // ------------------------------------------------------------------ paragraph spacing

    [TestMethod]
    [Requirement("FR-LYT-201")]
    public void ParagraphSpacing_CountsPercentagesOfTheSingleLine_WhateverTheLineSpacingIs()
    {
        var style = new LayoutParagraphStyle { SpaceBefore = new LayoutSpacing(false, 0.5f), SpaceAfter = new LayoutSpacing(true, 20) };

        // Measured: 24 pt before a 40 pt line at 80 %, 100 % and 150 %.
        foreach (double percent in new[] { 0.8, 1, 1.5 })
        {
            LineMetrics line = Compute(percent, LayoutFontAlignment.Auto, Font("Arial", 40));

            Assert.AreEqual(24, ParagraphSpacing.GetBefore(style, line, isFirst: false, spaceFirstLast: false, s_powerPoint), 1e-6);
            Assert.AreEqual(20, ParagraphSpacing.GetAfter(style, line, isLast: false, spaceFirstLast: false, s_powerPoint), 1e-6);
            }
    }

    [TestMethod]
    [Requirement("FR-LYT-201")]
    public void FirstAndLastSpace_NeedTheBodyProperty()
    {
        var style = new LayoutParagraphStyle { SpaceBefore = new LayoutSpacing(true, 20), SpaceAfter = new LayoutSpacing(true, 30) };
        LineMetrics line = Compute(1, LayoutFontAlignment.Auto, Font("Arial", 40));

        Assert.AreEqual(0, ParagraphSpacing.GetBefore(style, line, isFirst: true, spaceFirstLast: false, s_powerPoint));
        Assert.AreEqual(0, ParagraphSpacing.GetAfter(style, line, isLast: true, spaceFirstLast: false, s_powerPoint));
        Assert.AreEqual(20, ParagraphSpacing.GetBefore(style, line, isFirst: true, spaceFirstLast: true, s_powerPoint));
        Assert.AreEqual(30, ParagraphSpacing.GetAfter(style, line, isLast: true, spaceFirstLast: true, s_powerPoint));
    }

    [TestMethod]
    [Requirement("FR-LYT-200")]
    [DataRow("Arial", 1.117, 0.905)]
    [DataRow("Calibri", 1.221, 0.952)]
    [DataRow("Times New Roman", 1.107, 0.891)]
    public void Charts_HaveLinesAsHighAsTheirFont(string font, double height, double ascent)
    {
        var line = LineMetrics.Compute([Font(font, 40)], new LayoutSpacing(IsPoints: false, 1), 0, LayoutFontAlignment.Auto, LayoutCompatibility.PowerPointCharts);

        Assert.AreEqual(height * 40, line.HeightPt, 0.05);
        Assert.AreEqual(ascent * 40, line.BaselinePt, 0.05);
    }

    [TestMethod]
    [Requirement("FR-LYT-200")]
    [DataRow("Arial", 1.150, 0.938)]
    [DataRow("Calibri", 1.221, 0.952)]
    [DataRow("Times New Roman", 1.150, 0.933)]
    public void ChartTitles_HaveTheExternalLeadingAboveEachLine(string font, double height, double ascent)
    {
        var line = LineMetrics.Compute([Font(font, 40)], new LayoutSpacing(IsPoints: false, 1), 0, LayoutFontAlignment.Auto, LayoutCompatibility.PowerPointChartTitles);

        Assert.AreEqual(height * 40, line.HeightPt, 0.05);
        Assert.AreEqual(ascent * 40, line.BaselinePt, 0.05);
    }

    [TestMethod]
    [Requirement("FR-LYT-200")]
    public void Charts_DifferFromSlidesInTheHeightOfLinesOnly()
    {
        Assert.AreEqual(LayoutCompatibility.PowerPoint, LayoutCompatibility.PowerPointCharts with { LineMetrics = LayoutCompatibility.PowerPoint.LineMetrics });
        Assert.AreNotEqual(LayoutCompatibility.PowerPoint, LayoutCompatibility.PowerPointCharts);
    }

    private static LineMetrics Compute(double percent, LayoutFontAlignment alignment, params LineSegmentMetrics[] segments)
    {
        return LineMetrics.Compute(segments, new LayoutSpacing(IsPoints: false, (float)percent), 0, alignment, s_powerPoint);
    }

    /// <summary>The Windows ascent and descent of the fonts that were measured.</summary>
    private static LineSegmentMetrics Font(string name, double size)
    {
        (double ascent, double descent) = name switch
        {
            "Arial" => (0.9053, 0.2119),
            "Calibri" => (0.9521, 0.2686),
            "Cambria" => (0.9502, 0.2222),
            "Times New Roman" => (0.8911, 0.2163),
            "Verdana" => (1.0054, 0.2100),
            "Segoe UI" => (1.0791, 0.2510),
            "Georgia" => (0.9170, 0.2192),
            "Consolas" => (0.9199, 0.2510),
            "Courier New" => (0.8325, 0.3003),
            "Javanese Text" => (1.2500, 1.0205),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };

        // The line gaps of their hhea tables; the Windows and the hhea heights of both fonts are equal, so that all of the gap is external leading.
        double leading = name switch
        {
            "Arial" => 67.0 / 2048,
            "Times New Roman" => 87.0 / 2048,
            _ => 0,
        };
        return new LineSegmentMetrics(size, ascent * size, descent * size) { LeadingPt = leading * size };
    }
}
