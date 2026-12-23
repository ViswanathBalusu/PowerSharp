// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The axes of extended charts (T16.14.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-105")]
[Requirement("FR-CHM-112")]
public sealed class ChartExAxisRoundTripTests
{
    private static string Space(string axes)
    {
        return ChartExText.Space(ChartExText.Series("waterfall", after: "<cx:axisId>0</cx:axisId>"), axes: axes);
    }

    [TestMethod]
    public void AValueAxis_HasAllItsParts()
    {
        Chart chart = ChartExText.RoundTrip(Space(
            "<cx:axis id=\"0\" hidden=\"1\"><cx:valScaling max=\"10\" min=\"auto\" majorUnit=\"2.5\" minorUnit=\"auto\"/><cx:title><cx:tx><cx:txData><cx:v>T</cx:v></cx:txData></cx:tx></cx:title><cx:units unit=\"thousands\"><cx:unitsLabel><cx:tx><cx:txData><cx:v>U</cx:v></cx:txData></cx:tx></cx:unitsLabel></cx:units>"
            + "<cx:majorGridlines><cx:spPr><a:ln w=\"9525\"/></cx:spPr></cx:majorGridlines><cx:minorGridlines/><cx:majorTickMarks type=\"out\"/><cx:minorTickMarks type=\"cross\"/><cx:tickLabels/><cx:numFmt formatCode=\"0.0\" sourceLinked=\"0\"/><cx:spPr><a:noFill/></cx:spPr></cx:axis>"));

        ChartAxis axis = chart.PlotArea.Axes[0];
        Assert.AreEqual((AxisKind.Value, true, null, 10d, 2.5, null), (axis.Kind, axis.IsHidden, axis.Scaling.Minimum, axis.Scaling.Maximum, axis.MajorUnit, axis.MinorUnit));
        Assert.AreEqual(("T", "U", BuiltInDisplayUnit.Thousands), (axis.Title!.Text!.PlainText, axis.DisplayUnits!.Label!.Text!.PlainText, axis.DisplayUnits.BuiltIn));
        Assert.AreEqual((TickMark.Outside, TickMark.Cross, TickLabelPosition.NextTo), (axis.MajorTickMark, axis.MinorTickMark, axis.TickLabelPosition));
        Assert.IsNotNull(axis.MajorGridlines);
        Assert.IsNotNull(axis.MinorGridlines);
        Assert.AreEqual("0.0", axis.NumberFormat!.Value.FormatCode);
    }

    [TestMethod]
    [DataRow("0.50", 50)]
    [DataRow("1.5", 150)]
    [DataRow("0.066", 7)]
    [DataRow("auto", null)]
    public void TheGapWidth_IsAPercentage(string text, int? expected)
    {
        Chart chart = ChartExText.RoundTrip(Space("<cx:axis id=\"0\"><cx:catScaling gapWidth=\"" + text + "\"/></cx:axis>"));
        ChartAxis axis = chart.PlotArea.Axes[0];
        Assert.AreEqual((AxisKind.Category, expected), (axis.Kind, axis.CategoryGapWidth));

        axis.CategoryGapWidth = 25;
        Assert.Contains("<cx:catScaling gapWidth=\"0.25\"/>", ChartExText.Write(chart));
    }

    [TestMethod]
    public void AnAxisWithoutLabelsAndMarks_HasNone()
    {
        Chart chart = ChartExText.RoundTrip(Space("<cx:axis id=\"0\"><cx:catScaling/></cx:axis>"));
        ChartAxis axis = chart.PlotArea.Axes[0];
        Assert.AreEqual((TickMark.None, TickMark.None, TickLabelPosition.None, false), (axis.MajorTickMark, axis.MinorTickMark, axis.TickLabelPosition, axis.IsHidden));

        axis.TickLabelPosition = TickLabelPosition.NextTo;
        axis.MajorTickMark = TickMark.Inside;
        Assert.Contains("<cx:catScaling/><cx:majorTickMarks type=\"in\"/><cx:tickLabels/></cx:axis>", ChartExText.Write(chart));
    }

    [TestMethod]
    public void AnAxisThatIsMissing_IsReportedAndKept()
    {
        string space = Space("<cx:axis id=\"3\"><cx:catScaling/></cx:axis>");
        ChartDeck deck = ChartExText.Deck(space);
        Chart chart = deck.LoadChart();
        Assert.AreEqual("PS1604", deck.Codes);
        Assert.AreEqual(space, ChartExText.Write(chart));
    }

    [TestMethod]
    public void NumbersThatAreNone_AreReported()
    {
        ChartDeck deck = ChartExText.Deck(Space("<cx:axis id=\"0\"><cx:valScaling max=\"INF\" majorUnit=\"-1\"/></cx:axis><cx:axis><cx:catScaling/></cx:axis>"));
        ChartAxis axis = deck.LoadChart().PlotArea.Axes[0];
        Assert.AreEqual((null, null), (axis.Scaling.Maximum, axis.MajorUnit));
        Assert.Contains("PS1602", deck.Codes);
    }
}
