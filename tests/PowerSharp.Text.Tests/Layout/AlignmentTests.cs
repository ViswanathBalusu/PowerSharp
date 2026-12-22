// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// Alignment, justification and visual order (T12.05.07, FR-LYT-202, FR-LYT-203, FR-LYT-206, FR-LYT-212). The expected positions were
/// measured in PowerPoint 16.0 build 20625 (Windows, Office Home and Business 2019) at 20 pt with <c>TextRange.BoundLeft</c> (error 0.02 pt).
/// The test fonts have the advances that PowerPoint gave for Arial and Yu Gothic: H 14.5 pt, space 5.5 pt, an ideograph 20 pt, a Thai letter
/// 8 pt and vav 4.88 pt.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AlignmentTests
{
    private const string Han = "\u4E00";
    private const string Stop = "\u3002";
    private const string Thai = "\u0E01";
    private const string Vav = "\u05D5";
    private const string VavWord = Vav + Vav + Vav;

    private static readonly byte[] s_latin = Font("Latin", null, ("H-", 725), (" \u00A0", 275), (Vav, 244), (Thai, 400), ("\u0627", 206), ("\u00AD", 0));
    private static readonly byte[] s_wide = Font("Wide", null, (Han + Stop + "\u3000", 1000));

    // ------------------------------------------------------------------ left, centre, right

    [TestMethod]
    [Requirement("FR-LYT-202")]
    [DataRow(LayoutAlignment.Left, false, "0 14.5 29 34.5 49 63.5 69 74.5")]
    [DataRow(LayoutAlignment.Center, false, "33.25 47.75 62.25 67.75 82.25")]
    [DataRow(LayoutAlignment.Right, false, "66.5 81 95.5 101 115.5")]
    [DataRow(LayoutAlignment.Left, true, "66.5 81 95.5 101 115.5")]
    public void Content_StandsInTheAreaWithoutTheSpaceAtItsEnd(LayoutAlignment alignment, bool rightToLeft, string expected)
    {
        // Left in a right-to-left paragraph is the left edge; "HH HH" keeps its own direction.
        string text = "HH HH   ";
        string[] all = expected.Split(' ');
        if (rightToLeft)
        {
            all = ["0", "14.5", "29", "34.5", "49"];
        }

        AssertPositions(string.Join(' ', all.Take(5)), Align(text, alignment, 130, rightToLeft)[0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-202")]
    [Requirement("FR-LYT-206")]
    [DataRow(LayoutAlignment.Right, "125.12 120.25 115.37 109.87 105 100.12 95.25 89.75 84.87 80 75.12 69.62 64.75")]
    [DataRow(LayoutAlignment.Center, "92.75 87.88 83 77.5 72.63 67.75 62.88 57.38 52.5 47.63 42.75 37.25 32.38")]
    [DataRow(LayoutAlignment.Left, "60.38 55.51 50.63 45.13 40.26 35.38 30.51 25.01 20.13 15.26 10.38 4.88 0.01")]
    [DataRow(LayoutAlignment.Justify, "125.12 120.25 115.37 109.87 105 100.12 95.25 89.75 84.87 80 75.12 69.62 64.75")]
    public void RightToLeftParagraph_KeepsLeftAndRight_AndReadsFromTheRight(LayoutAlignment alignment, string expected)
    {
        double[] positions = Align(VavWord + " " + VavWord + " " + VavWord + " " + Vav, alignment, 130, rightToLeft: true)[0];

        // A letter is 4.875 pt wide in PowerPoint and 4.88 pt in the test font: 0.05 pt after ten letters, and the error of the measurement.
        AssertPositions(expected, positions, 0.07);
    }

    [TestMethod]
    [Requirement("FR-LYT-206")]
    public void MixedDirections_AreReorderedOnEachLine()
    {
        // Measured: "HH", two and three vavs with a space, "HH": the words of the right-to-left run change places.
        double[] positions = Align("HH " + Vav + Vav + " " + VavWord + " HH", LayoutAlignment.Left, 300)[0];

        AssertPositions("0 14.5 29 59.52 54.64 49.14 44.26 39.38 34.5 64.4 69.9 84.4", positions);
    }

    // ------------------------------------------------------------------ justification

    [TestMethod]
    [Requirement("FR-LYT-203")]
    [DataRow(LayoutAlignment.Justify)]
    [DataRow(LayoutAlignment.JustifyLow)]
    [DataRow(LayoutAlignment.ThaiDistributed)]
    public void Justify_WidensSpaces_NotTheLastLine(LayoutAlignment alignment)
    {
        double[][] lines = Align("HH HH HH HH HH", alignment, 130);

        AssertPositions("0 14.5 29 50.5 65 79.5 101 115.5", lines[0]);
        AssertPositions("0 14.5 29 34.5 49", lines[1]);
    }

    [TestMethod]
    [Requirement("FR-LYT-203")]
    public void Justify_FillsTheLineBeforeABreak()
    {
        double[][] lines = Align("HH HH\vHH HH", LayoutAlignment.Justify, 130);
        double[][] typographic = Align("HH HH\vHH HH", LayoutAlignment.Justify, 130, profile: LayoutCompatibility.Typographic);

        AssertPositions("0 14.5 29 101 115.5", lines[0]);
        AssertPositions("0 14.5 29 34.5 49", lines[1]);
        AssertPositions("0 14.5 29 34.5 49", typographic[0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-203")]
    public void Justify_WidensNoBreakSpaces()
    {
        AssertPositions("0 14.5 29 50.5 65 79.5 101 115.5", Align("HH\u00A0HH HH HH HH", LayoutAlignment.Justify, 130)[0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-203")]
    public void Justify_OpensGapsBetweenIdeographs()
    {
        AssertPositions("0 22 44 66 88 110", Align(Repeat(Han, 9), LayoutAlignment.Justify, 130)[0]);
        AssertPositions("0 22 44 66 88 110", Align(Han + Han + "\u3000" + Repeat(Han, 8), LayoutAlignment.Justify, 130)[0]);

        // The gap between two Latin letters stays closed.
        AssertPositions("0 20.2 40.4 54.9 69.6 89.8 110", Align(Han + Han + "HH" + Repeat(Han, 8), LayoutAlignment.Justify, 130)[0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-203")]
    public void Justify_FirstWidensSpacesToHalfAnEm()
    {
        AssertPositions("0 20 40 60 70 90 110", Align(Repeat(Han, 3) + " " + Repeat(Han, 7), LayoutAlignment.Justify, 130)[0]);
        AssertPositions("0 21.67 43.34 55 76.67 98.34 110", Align(Han + Han + " " + Han + Han + " " + Repeat(Han, 7), LayoutAlignment.Justify, 130)[0]);
        AssertPositions("0 20.2 40.4 50.6 65.1 79.6 89.8 110", Align(Han + Han + " HH " + Han + Han + "HH HH", LayoutAlignment.Justify, 130)[0]);
        AssertPositions("0 20 27.5 47.5 55 75 95 115", Align(Han + " " + Han + " " + Repeat(Han, 4) + " " + Repeat(Han, 3), LayoutAlignment.Justify, 135)[0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-203")]
    public void LowJustificationAndThaiDistribution_LeaveIdeographsTogether()
    {
        foreach (LayoutAlignment alignment in new[] { LayoutAlignment.JustifyLow, LayoutAlignment.ThaiDistributed })
        {
            AssertPositions("0 20 40 60 80 100", Align(Repeat(Han, 9), alignment, 130)[0]);
            AssertPositions("0 20 40 55 75 95 110", Align(Han + Han + " " + Han + Han + " " + Repeat(Han, 7), alignment, 130)[0]);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-203")]
    public void Justify_LeavesTheTextBeforeATab()
    {
        AssertPositions("0 14.5 29 72 86.5 101 116 130.5", Align("HH\tHH HH HH HH", LayoutAlignment.Justify, 145)[0]);
        AssertPositions("0 14.5 29 72 87.75 103.5 114.75 130.5", Align("HH\tHH HH HH HH", LayoutAlignment.Distributed, 145)[0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-203")]
    public void Justify_RightToLeft_EndsAtTheLeftEdge()
    {
        string text = string.Join(' ', Enumerable.Repeat(VavWord, 9)) + " " + Vav;
        double[] positions = Align(text, LayoutAlignment.Justify, 125, rightToLeft: true)[0];

        // Measured: five gaps of 7.46 pt between six words; the last letter ends at the left edge.
        AssertPositions("120.12 115.24 110.36 102.93 98.05 93.17 88.29 80.86", positions[..8], 0.05);
        Assert.AreEqual(0, positions[^1], 0.02);
    }

    // ------------------------------------------------------------------ distribution

    [TestMethod]
    [Requirement("FR-LYT-203")]
    public void Distributed_SpreadsAllClustersOnEveryLine()
    {
        double[][] lines = Align("HH HH HH HH", LayoutAlignment.Distributed, 130);

        AssertPositions("0 17.79 35.58 48.86 66.65 84.43 97.72 115.5", lines[0]);
        AssertPositions("0 115.5", lines[1]);
        AssertPositions("0 55 110", Align(Repeat(Han, 9), LayoutAlignment.Distributed, 130)[1]);
        AssertPositions("0 20.17 40.33 55 69.67 89.83 110", Align(Han + Han + "HH" + Repeat(Han, 8), LayoutAlignment.Distributed, 130)[0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-203")]
    public void Distributed_WithoutAGap_IsCentred()
    {
        AssertPositions("57.75", Align("H", LayoutAlignment.Distributed, 130)[0]);

        // Eight Thai letters, which stay together.
        double[][] lines = Align(Repeat(Thai, 8), LayoutAlignment.Distributed, 125);
        AssertPositions("30.5 38.5 46.5 54.5 62.5 70.5 78.5 86.5", lines[0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-203")]
    public void ThaiDistribution_SpreadsLettersAndSpacesAlike()
    {
        // Measured without spaces: 13 gaps share the 13 pt that 14 letters leave.
        double[][] lines = Align(Repeat(Thai, 22), LayoutAlignment.ThaiDistributed, 125);

        AssertPositions("0 9 18 27 36 45 54 63 72 81 90 99 108 117", lines[0]);
        AssertPositions("0 8 16 24 32 40 48 56", lines[1]);
    }

    // ------------------------------------------------------------------ hanging punctuation

    [TestMethod]
    [Requirement("FR-LYT-212")]
    [DataRow(LayoutAlignment.Left, "0 20 40 60 80 100 120")]
    [DataRow(LayoutAlignment.Right, "0 20 40 60 80 100 120")]
    [DataRow(LayoutAlignment.Justify, "0 20.83 41.67 62.5 83.33 104.17 125")]
    public void FullStop_HangsBehindTheEnd(LayoutAlignment alignment, string expected)
    {
        AssertPositions(expected, Align(Repeat(Han, 6) + Stop + Repeat(Han, 3), alignment, 125)[0]);
        AssertPositions(expected, Align(Repeat(Han, 6) + Stop, alignment, 125)[0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-212")]
    public void WithoutHanging_TheFullStopTakesACharacterToTheNextLine()
    {
        double[][] lines = Align(Repeat(Han, 6) + Stop + Repeat(Han, 3), LayoutAlignment.Justify, 125, hanging: false);

        AssertPositions("0 26.25 52.5 78.75 105", lines[0]);
        AssertPositions("0 20 40 60 80", lines[1]);
    }

    // ------------------------------------------------------------------ order

    [TestMethod]
    [Requirement("FR-LYT-206")]
    public void Order_GivesTheSegmentsFromLeftToRight()
    {
        using FontProvider provider = Provider(s_latin, s_wide);
        BrokenParagraph result = Break(provider, "HH " + VavWord + " HH", LayoutAlignment.Left, 300, rightToLeft: true, hanging: true);

        VisualSegment[] order = VisualOrder.Order(result, result.Lines[0]);

        // Level 2 for the Latin words, 1 for the rest: the last word stands first. The space before the Hebrew word is a piece of its own.
        Assert.AreEqual("7:2 3:1 2:1 0:2", string.Join(' ', order.Select(static s => string.Create(CultureInfo.InvariantCulture, $"{s.FirstCluster}:{s.Level}"))));
    }

    [TestMethod]
    [Requirement("FR-LYT-206")]
    public void Hyphen_StandsAfterTheLastCluster()
    {
        using FontProvider provider = Provider(s_latin, s_wide);
        BrokenParagraph result = Break(provider, "HH\u00ADHH", LayoutAlignment.Right, 50, rightToLeft: false, hanging: true);

        AlignedLine line = LineAligner.Align(result, result.Lines[0], 50, LayoutCompatibility.PowerPoint);

        Assert.IsTrue(line.Segments[^1].IsHyphen);
        Assert.AreEqual(35.5, line.Clusters[^1].LeftPt, 1e-4);
        Assert.AreEqual(43.5, line.WidthPt, 1e-4);
    }

    private static string Repeat(string text, int count)
    {
        return string.Concat(Enumerable.Repeat(text, count));
    }

    /// <summary>Gets the left edge of every cluster of each line in text order.</summary>
    private static double[][] Align(string text, LayoutAlignment alignment, float width, bool rightToLeft = false, bool hanging = true, LayoutCompatibility? profile = null)
    {
        using FontProvider provider = Provider(s_latin, s_wide);
        BrokenParagraph result = Break(provider, text, alignment, width, rightToLeft, hanging);
        return
        [
            .. result.Lines.Select(line => LineAligner.Align(result, line, width, profile ?? LayoutCompatibility.PowerPoint)
                .Clusters.OrderBy(static c => c.Index).Select(static c => c.LeftPt).ToArray()),
        ];
    }

    private static BrokenParagraph Break(FontProvider provider, string text, LayoutAlignment alignment, float width, bool rightToLeft, bool hanging)
    {
        LayoutRunStyle run = Style("Latin", "Wide", size: 20);
        var style = new LayoutParagraphStyle { Alignment = alignment, RightToLeft = rightToLeft, HangingPunctuation = hanging };
        string[] parts = text.Split('\v');
        (string, LayoutRunStyle)[] runs = parts.Length == 1 ? [(text, run)] : [(parts[0], run), ("\v", run), (parts[1], run)];
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(Paragraph(style, runs));
        var shaper = new ParagraphShaper(provider);
        return new LineBreaker(shaper).Break(
            shaper.Shape(paragraph),
            LineBreakOpportunities.Create(paragraph, null, LineBreakBehavior.PowerPoint),
            LineBreakSettings.Create(style, width, wrap: true));
    }

    private static void AssertPositions(string expected, double[] actual, double tolerance = 0.025)
    {
        double[] wanted = [.. expected.Split(' ').Select(static v => double.Parse(v, CultureInfo.InvariantCulture))];
        string seen = string.Join(' ', actual.Select(static v => v.ToString("0.##", CultureInfo.InvariantCulture)));
        Assert.HasCount(wanted.Length, actual, seen);
        for (int i = 0; i < wanted.Length; i++)
        {
            Assert.AreEqual(wanted[i], actual[i], tolerance, seen);
        }
    }
}
