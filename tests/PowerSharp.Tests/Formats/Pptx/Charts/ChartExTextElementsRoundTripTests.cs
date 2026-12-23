// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The title, the legend, the labels and the points of extended charts (T16.14.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-106")]
[Requirement("FR-CHM-094")]
[Requirement("FR-CHM-219")]
public sealed class ChartExTextElementsRoundTripTests
{
    private const string Red = "<cx:spPr><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></cx:spPr>";
    private const string Hierarchy = "<cx:data id=\"0\"><cx:strDim type=\"cat\"><cx:lvl ptCount=\"2\"><cx:pt idx=\"0\">a</cx:pt><cx:pt idx=\"1\">b</cx:pt></cx:lvl><cx:lvl ptCount=\"2\"><cx:pt idx=\"0\">A</cx:pt></cx:lvl></cx:strDim></cx:data>";

    [TestMethod]
    public void ATitle_HasItsSide()
    {
        Chart chart = ChartExText.RoundTrip(ChartExText.Space(
            ChartExText.Series("funnel"),
            title: "<cx:title pos=\"l\" align=\"min\" overlay=\"1\"><cx:tx><cx:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Title</a:t></a:r></a:p></cx:rich></cx:tx><cx:spPr><a:noFill/></cx:spPr><cx:offset x=\"1\" y=\"2\"/></cx:title>"));
        Assert.AreEqual(("Title", ChartSidePosition.Left, ChartSideAlignment.Minimum, true), (chart.Title!.GetEffectiveText(), chart.Title.SidePosition, chart.Title.SideAlignment, chart.Title.Overlay));

        chart.Title.SidePosition = ChartSidePosition.Bottom;
        chart.Title.Overlay = false;
        Assert.Contains("<cx:title pos=\"b\" align=\"min\" overlay=\"0\">", ChartExText.Write(chart));
    }

    [TestMethod]
    public void AnEmptyTitle_IsAutomatic()
    {
        Chart chart = ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series("funnel"), title: "<cx:title/>"));
        Assert.IsNotNull(chart.Title);
        Assert.IsNull(chart.Title.SidePosition);
    }

    [TestMethod]
    public void ALegend_HasItsSide()
    {
        Chart chart = ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series("funnel"), legend: "<cx:legend pos=\"b\" align=\"max\" overlay=\"0\"><cx:spPr><a:noFill/></cx:spPr></cx:legend>"));
        Assert.AreEqual((LegendPosition.Bottom, ChartSideAlignment.Maximum, false), (chart.Legend!.Position, chart.Legend.SideAlignment, chart.Legend.Overlay));
        Assert.AreEqual(LegendPosition.Right, ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series("funnel"), legend: "<cx:legend/>")).Legend!.Position);
    }

    [TestMethod]
    public void Labels_AreThoseOfTheSeriesAndItsPoints()
    {
        const string Labels = "<cx:dataLabels pos=\"outEnd\"><cx:numFmt formatCode=\"0\" sourceLinked=\"0\"/><cx:visibility seriesName=\"0\" categoryName=\"1\" value=\"1\"/><cx:separator>; </cx:separator>"
            + "<cx:dataLabel idx=\"1\" pos=\"inEnd\">" + Red + "<cx:visibility value=\"0\"/></cx:dataLabel><cx:dataLabelHidden idx=\"0\"/></cx:dataLabels>";
        ChartSeries series = ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series("waterfall", Labels))).Series.Single();

        DataLabelSettings labels = series.DataLabels!;
        Assert.AreEqual((false, true, true, "; ", DataLabelPosition.OutsideEnd), (labels.ShowSeriesName, labels.ShowCategoryName, labels.ShowValue, labels.Separator, labels.Position));
        Assert.AreEqual((true, false), (labels.Labels[0].IsDeleted, labels.Labels[1].IsDeleted));
        Assert.AreEqual((1, DataLabelPosition.InsideEnd, false), (labels.Labels[1].Index, labels.Labels[1].Position, labels.Labels[1].ShowValue));
    }

    [TestMethod]
    public void LabelsThatAnExtendedChartCannotHave_AreRefused()
    {
        Chart chart = ChartExText.Load(ChartExText.Space(ChartExText.Series("waterfall")));
        chart.Series.Single().GetOrCreateDataLabels().ShowPercentage = true;
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => ChartExText.Write(chart));
    }

    [TestMethod]
    public void Points_HaveTheirFormats()
    {
        // The second point says nothing, so that the model has no format for it.
        const string Point = "<cx:dataPt idx=\"0\">" + Red + "</cx:dataPt>";
        Chart chart = ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series("waterfall", Point + "<cx:dataPt idx=\"1\"/>")), ChartExText.Space(ChartExText.Series("waterfall", Point)));
        ChartSeries series = chart.Series.Single();
        Assert.IsTrue(series.PointFormats[0].Format.IsDeclared);

        series.ClearPointFormat(0);
        Assert.DoesNotContain("FF0000", ChartExText.Write(chart));
    }

    [TestMethod]
    [DataRow("treemap")]
    [DataRow("sunburst")]
    public void PointsOfAHierarchy_AreNumberedWithTheirParents(string layout)
    {
        // The numbers are 0 for A, 1 for a and 2 for b.
        string space = ChartExText.Space(
            ChartExText.Series(
                layout,
                "<cx:dataPt idx=\"0\">" + Red + "</cx:dataPt><cx:dataPt idx=\"2\">" + Red + "</cx:dataPt><cx:dataPt idx=\"9\">" + Red + "</cx:dataPt>"
                + "<cx:dataLabels><cx:dataLabel idx=\"1\"><cx:visibility value=\"1\"/></cx:dataLabel><cx:dataLabelHidden idx=\"0\"/><cx:dataLabelHidden idx=\"8\"/></cx:dataLabels>"),
            Hierarchy);
        Chart chart = ChartExText.RoundTrip(space);
        ChartSeries series = chart.Series.Single();
        Assert.AreEqual(1, series.PointFormats.Single().Index);
        Assert.AreEqual(0, series.DataLabels!.Labels.Single().Index);
        for (int point = 0; point < 2; point++)
        {
            HierarchyLevelFormat parent = series.Points[point].Levels.Single();
            Assert.AreEqual((1, true, true), (parent.Level, parent.Format.IsDeclared, parent.Label!.IsDeleted));
        }

        series.Points[1].Levels.Single().Format.Fill = Fill.None;
        series.ClearPointFormat(1);
        Assert.Contains("<cx:dataPt idx=\"0\"><cx:spPr><a:noFill/></cx:spPr></cx:dataPt><cx:dataPt idx=\"9\">", ChartExText.Write(chart));
    }

    [TestMethod]
    public void ACopyOfAHierarchy_IsWrittenTheSame()
    {
        string space = ChartExText.Space(ChartExText.Series("sunburst", "<cx:dataPt idx=\"0\">" + Red + "</cx:dataPt><cx:dataLabels><cx:dataLabelHidden idx=\"0\"/></cx:dataLabels>"), Hierarchy);
        Assert.AreEqual(space, ChartExText.Write(new ChartCloner().Clone(ChartExText.Load(space))));
    }
}
