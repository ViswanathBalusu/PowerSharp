// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.Geometry;

[TestClass]
public sealed class ChartSplineTests
{
    private const double Tension = 1.0 / 6;

    [TestMethod]
    public void GetControls_EvenPoints_AreAtThirds()
    {
        (Vector2 first, Vector2 second) = ChartSpline.GetControls(new(0, 0), new(30, 30), new(60, 60), new(90, 90), Tension);

        AssertPoint(40, 40, first);
        AssertPoint(50, 50, second);
    }

    // The longer control vector is at most half as long as the segment, and the other one is shortened with it.
    [TestMethod]
    public void GetControls_ShortSegment_ShortensBothSides()
    {
        (Vector2 first, Vector2 second) = ChartSpline.GetControls(new(0, 0), new(100, 0), new(110, 0), new(400, 0), Tension);

        AssertPoint(100 + (5 * 110 / 300f), 0, first);
        AssertPoint(105, 0, second);
    }

    [TestMethod]
    public void GetControls_EqualPoints_AreThePoints()
    {
        (Vector2 first, Vector2 second) = ChartSpline.GetControls(new(0, 0), new(5, 5), new(5, 5), new(90, 7), Tension);

        AssertPoint(5, 5, first);
        AssertPoint(5, 5, second);
    }

    [TestMethod]
    public void GetMissing_EndOfTheSeries_IsMirrored()
    {
        AssertPoint(-10, -5, ChartSpline.GetMissing(new(0, 0), new(10, 5), isSeriesEnd: true));
        AssertPoint(0, 0, ChartSpline.GetMissing(new(0, 0), new(10, 5), isSeriesEnd: false));
    }

    // What PowerPoint 16 drew for the same charts, read from the vectors of its PDF files, which are exact to 0.12 points.
    [TestMethod]
    [DataRow(BlanksDisplay.Gap, "116.67,222 124.07,206 153.7,142 161.11,126 250,102 257.41,118 287.04,182 294.44,198")]
    [DataRow(BlanksDisplay.Span, "116.67,222 124.07,206 138.89,146 161.11,126 183.33,106 227.78,90 250,102 272.22,114 272.22,190 294.44,198 316.67,206 368.52,158 383.33,150")]
    [DataRow(BlanksDisplay.Zero, "72.222,270 87.037,254 101.85,246 116.67,222 131.48,198 146.3,118 161.11,126 175.93,134 190.74,274 205.56,270 220.37,266 235.19,114 250,102 264.81,90 279.63,170 294.44,198 309.26,226 324.07,278 338.89,270 353.7,262 368.52,150 383.33,150 398.15,150 412.96,230 427.78,270")]
    public void Draw_SmoothLine_IsThatOfPowerPoint(BlanksDisplay blanks, string expected)
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false));
        deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.DisplayBlanksAs = blanks;
        FamilyTestChart.AddSeries(group, null, 1, null, 2, 6, null, 7, 3, null, 5, null).Smooth = true;
        FamilyTestChart.HideMarkers(group);

        string[] items = FamilyTestChart.List(deck.Build());

        double[] actual = Numbers(items.Single()["line 1 010000 ".Length..]);
        double[] wanted = Numbers(expected);
        Assert.HasCount(wanted.Length, actual);
        for (int i = 0; i < wanted.Length; i++)
        {
            Assert.AreEqual(wanted[i], actual[i], 0.12, items[0]);
        }
    }

    private static double[] Numbers(string path)
    {
        return [.. path.Split([' ', ',', 'M', 'L', 'C'], StringSplitOptions.RemoveEmptyEntries).Select(static text => double.Parse(text, System.Globalization.CultureInfo.InvariantCulture))];
    }

    private static void AssertPoint(float x, float y, Vector2 actual)
    {
        Assert.AreEqual(x, actual.X, 0.001);
        Assert.AreEqual(y, actual.Y, 0.001);
    }
}
