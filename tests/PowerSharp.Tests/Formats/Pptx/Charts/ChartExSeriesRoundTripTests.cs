// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The series of extended charts and the properties of their layouts (T16.14.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-103")]
[Requirement("SR-CHM-104")]
[Requirement("FR-CHM-093")]
[Requirement("FR-CHM-213")]
[Requirement("FR-CHM-214")]
[Requirement("FR-CHM-215")]
[Requirement("FR-CHM-216")]
public sealed class ChartExSeriesRoundTripTests
{
    private const string Column = "clusteredColumn";

    private static ChartSeries Read(string layout, string properties)
    {
        return ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series(layout, after: properties))).Series.Single();
    }

    [TestMethod]
    public void Attributes_AreThoseOfTheSeries()
    {
        const string Text = "<cx:tx><cx:txData><cx:f>Sheet1!$B$1</cx:f><cx:v>Sales</cx:v></cx:txData></cx:tx><cx:spPr><a:noFill/></cx:spPr>";
        Chart chart = ChartExText.RoundTrip(ChartExText.Space(
            ChartExText.Series("boxWhisker", Text, attributes: " hidden=\"1\" uniqueId=\"{00000000-0000-0000-0000-000000000001}\" formatIdx=\"4\"") + ChartExText.Series("boxWhisker", "<cx:tx><cx:txData><cx:v>B</cx:v></cx:txData></cx:tx>")));

        ChartSeries hidden = chart.PlotArea.GroupList.Single().SeriesList[0];
        ChartSeries shown = chart.PlotArea.GroupList.Single().SeriesList[1];
        Assert.AreEqual((true, "{00000000-0000-0000-0000-000000000001}", 4, 0), (hidden.IsFiltered, hidden.UniqueId, hidden.Index, hidden.Order));
        Assert.AreEqual((false, null, 1, 1), (shown.IsFiltered, shown.UniqueId, shown.Index, shown.Order));
        Assert.AreEqual(("Sales", "Sheet1!$B$1", "B"), (hidden.Name.PlainText, hidden.Name.Formula, shown.Name.PlainText));
    }

    [TestMethod]
    public void HiddenLines_StayWhereTheyWere()
    {
        const string Line = "<cx:series layoutId=\"paretoLine\" ownerIdx=\"0\" formatIdx=\"1\"><cx:spPr><a:ln w=\"9525\"/></cx:spPr><cx:axisId val=\"2\"/></cx:series>";
        const string Axes = ChartExText.Axes + "<cx:axis id=\"2\"><cx:valScaling max=\"1\" min=\"0\"/><cx:units unit=\"percentage\"/><cx:tickLabels/></cx:axis>";
        Chart chart = ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series(Column, after: "<cx:layoutPr><cx:aggregation/></cx:layoutPr><cx:axisId val=\"0\"/><cx:axisId val=\"1\"/>", attributes: " formatIdx=\"0\"") + Line, axes: Axes));

        ChartSeries series = chart.Series.Single();
        Assert.AreEqual(ChartType.Pareto, series.Type);
        var settings = (ParetoSettings)series.Extended!;
        Assert.AreEqual(HistogramBinMode.ByCategory, settings.Binning!.Mode);
        Assert.IsTrue(settings.LineFormat.IsDeclared);
        Assert.HasCount(3, series.Group.Axes);
    }

    [TestMethod]
    public void ALineWithoutColumns_IsKept()
    {
        string space = ChartExText.Space(ChartExText.Series(Column) + "<cx:series layoutId=\"paretoLine\" ownerIdx=\"7\"/>");
        ChartDeck deck = ChartExText.Deck(space);
        Chart chart = deck.LoadChart();

        Assert.AreEqual("PS1602", deck.Codes);
        Assert.AreEqual(ChartType.Histogram, chart.Series.Single().Type);
        Assert.AreEqual(space, ChartExText.Write(chart));
    }

    [TestMethod]
    [DataRow("<cx:series layoutId=\"spiral\"><cx:dataId val=\"0\"/></cx:series>", "PS1616", DisplayName = "an unknown layout")]
    [DataRow("<cx:series><cx:dataId val=\"0\"/></cx:series>", "PS1616", DisplayName = "no layout")]
    public void UnknownLayouts_AreKept(string unknown, string code)
    {
        string space = ChartExText.Space(unknown + ChartExText.Series("funnel"));
        ChartDeck deck = ChartExText.Deck(space);
        Chart chart = deck.LoadChart();

        Assert.AreEqual(code, deck.Codes);
        Assert.AreEqual((ChartType.Funnel, 1), (chart.Series.Single().Type, chart.Series.Single().Order));
        Assert.AreEqual(space, ChartExText.Write(chart));
    }

    [TestMethod]
    public void AnotherLayout_IsKept()
    {
        string space = ChartExText.Space(ChartExText.Series("funnel") + ChartExText.Series("treemap"));
        ChartDeck deck = ChartExText.Deck(space);
        Chart chart = deck.LoadChart();

        Assert.AreEqual("PS1602", deck.Codes);
        Assert.HasCount(1, chart.Series);
        Assert.AreEqual(space, ChartExText.Write(chart));
    }

    [TestMethod]
    public void Binning_HasItsLimits()
    {
        var size = (HistogramBinning)Read(Column, "<cx:layoutPr><cx:binning intervalClosed=\"l\" underflow=\"1.5\" overflow=\"auto\"><cx:binSize val=\"2.5\"/></cx:binning></cx:layoutPr>").Extended!;
        Assert.AreEqual((HistogramBinMode.BinWidth, 2.5, BinIntervalClosure.Left), (size.Mode, size.BinWidth, size.Closure));
        Assert.AreEqual((new BinLimit(BinLimitKind.Value, 1.5), new BinLimit(BinLimitKind.Automatic, 0)), (size.Underflow, size.Overflow));

        var count = (HistogramBinning)Read(Column, "<cx:layoutPr><cx:binning intervalClosed=\"r\"><cx:binCount val=\"7\"/></cx:binning></cx:layoutPr>").Extended!;
        Assert.AreEqual((HistogramBinMode.BinCount, 7, BinIntervalClosure.Right), (count.Mode, count.BinCount, count.Closure));
    }

    [TestMethod]
    public void ValuesAsText_AreReadButNotWritten()
    {
        // The schema of [MS-ODRAWXML] has these three as text, and PowerPoint refuses that form.
        const string AsText = "<cx:layoutPr><cx:binning><cx:binSize>2.5</cx:binSize></cx:binning></cx:layoutPr><cx:axisId>0</cx:axisId><cx:axisId>1</cx:axisId>";
        const string AsAttribute = "<cx:layoutPr><cx:binning><cx:binSize val=\"2.5\"/></cx:binning></cx:layoutPr><cx:axisId val=\"0\"/><cx:axisId val=\"1\"/>";
        Chart chart = ChartExText.RoundTrip(
            ChartExText.Space(ChartExText.Series(Column, after: AsText), axes: ChartExText.Axes),
            ChartExText.Space(ChartExText.Series(Column, after: AsAttribute), axes: ChartExText.Axes));
        Assert.AreEqual(2.5, ((HistogramBinning)chart.Series.Single().Extended!).BinWidth);
        Assert.HasCount(2, chart.Series.Single().Group.Axes);
    }

    [TestMethod]
    [DataRow("0", 1)]
    [DataRow("5000", 1000)]
    public void ABinCountOutsideTheRange_IsReported(string text, int expected)
    {
        ChartDeck deck = ChartExText.Deck(ChartExText.Space(ChartExText.Series(Column, after: "<cx:layoutPr><cx:binning><cx:binCount>" + text + "</cx:binCount></cx:binning></cx:layoutPr>")));
        Assert.AreEqual(expected, ((HistogramBinning)deck.LoadChart().Series.Single().Extended!).BinCount);
        Assert.AreEqual("PS1602", deck.Codes);
    }

    [TestMethod]
    public void OtherSettings_AreRead()
    {
        var box = (BoxWhiskerSettings)Read("boxWhisker", "<cx:layoutPr><cx:visibility meanLine=\"1\" meanMarker=\"0\" nonoutliers=\"1\" outliers=\"0\"/><cx:statistics quartileMethod=\"inclusive\"/></cx:layoutPr>").Extended!;
        Assert.AreEqual((true, false, true, false, QuartileMethod.Inclusive), (box.ShowMeanLine, box.ShowMeanMarkers, box.ShowInnerPoints, box.ShowOutliers, box.QuartileMethod));

        ChartSeries waterfall = Read("waterfall", "<cx:layoutPr><cx:visibility connectorLines=\"0\"/><cx:subtotals><cx:idx val=\"0\"/><cx:idx val=\"1\"/></cx:subtotals></cx:layoutPr>");
        Assert.IsFalse(((WaterfallSettings)waterfall.Extended!).ShowConnectorLines);
        Assert.AreEqual("0 1", string.Join(' ', ((WaterfallSettings)waterfall.Extended!).Subtotals));

        Assert.AreEqual(ParentLabelLayout.Banner, ((TreemapSettings)Read("treemap", "<cx:layoutPr><cx:parentLabelLayout val=\"banner\"/></cx:layoutPr>").Extended!).ParentLabelLayout);
    }

    [TestMethod]
    public void AbsentSettings_HaveTheirDefaultsAndAreNotWritten()
    {
        var box = (BoxWhiskerSettings)Read("boxWhisker", string.Empty).Extended!;
        Assert.AreEqual((false, true, true, true, QuartileMethod.Exclusive), (box.ShowMeanLine, box.ShowMeanMarkers, box.ShowInnerPoints, box.ShowOutliers, box.QuartileMethod));
        Assert.AreEqual(ParentLabelLayout.Overlapping, ((TreemapSettings)Read("treemap", "<cx:layoutPr/>").Extended!).ParentLabelLayout);
        Assert.IsTrue(((WaterfallSettings)Read("waterfall", "<cx:layoutPr><cx:visibility/></cx:layoutPr>").Extended!).ShowConnectorLines);
    }

    [TestMethod]
    public void SettingsOfAnotherLayout_AreKept()
    {
        _ = Read("funnel", "<cx:layoutPr><cx:parentLabelLayout val=\"banner\"/><cx:statistics quartileMethod=\"inclusive\"/><cx:extLst><cx:ext uri=\"{A}\"/></cx:extLst></cx:layoutPr>");
    }

    [TestMethod]
    public void AColorScale_IsReadAndEdited()
    {
        const string Colors = "<cx:valueColors><cx:minColor><a:srgbClr val=\"FF0000\"/></cx:minColor><cx:midColor><a:schemeClr val=\"accent1\"/></cx:midColor><cx:maxColor><a:srgbClr val=\"0000FF\"/></cx:maxColor></cx:valueColors>"
            + "<cx:valueColorPositions count=\"3\"><cx:min><cx:extremeValue/></cx:min><cx:mid><cx:percent val=\"40\"/></cx:mid><cx:max><cx:number val=\"9.5\"/></cx:max></cx:valueColorPositions>";
        Chart chart = ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series("regionMap", Colors)));
        var map = (RegionMapSettings)chart.Series.Single().Extended!;
        ValueColorScale scale = map.ValueColors!;
        Assert.AreEqual((default, new ColorScalePosition(ColorScalePositionKind.Percent, 40), new ColorScalePosition(ColorScalePositionKind.Number, 9.5)), (scale.MinPosition, scale.MidPosition!.Value, scale.MaxPosition));

        map.ValueColors = scale with { Mid = null, MidPosition = null, MaxPosition = default };
        Assert.Contains("<cx:valueColorPositions count=\"2\"><cx:min><cx:extremeValue/></cx:min><cx:max><cx:extremeValue/></cx:max></cx:valueColorPositions>", ChartExText.Write(chart));
        map.ValueColors = null;
        Assert.DoesNotContain("valueColor", ChartExText.Write(chart));
    }

    [TestMethod]
    [DataRow("<cx:valueColors/>")]
    [DataRow("<cx:valueColorPositions count=\"2\"/>")]
    public void AnEmptyColorScale_StaysUntilItIsRemoved(string empty)
    {
        Chart chart = ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series("regionMap", empty)));
        var map = (RegionMapSettings)chart.Series.Single().Extended!;

        Assert.IsNull(map.ValueColors);
        Assert.Contains(empty, ChartExText.Write(chart));
        map.ValueColors = null;
        Assert.DoesNotContain("valueColor", ChartExText.Write(chart));
    }

    [TestMethod]
    [DataRow("<cx:valueColors><cx:minColor/><cx:minColor/></cx:valueColors>", "<cx:valueColors/>")]
    [DataRow("<cx:valueColors><cx:minColor/><cx:minColor><a:srgbClr val=\"FF0000\"/></cx:minColor></cx:valueColors>", "<cx:valueColors><cx:minColor><a:srgbClr val=\"FF0000\"/></cx:minColor></cx:valueColors>")]
    public void AnEmptyColor_GivesWayToOneBehindIt(string xml, string expected)
    {
        Chart chart = ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series("regionMap", xml)), ChartExText.Space(ChartExText.Series("regionMap", expected)));

        Assert.IsNull(((RegionMapSettings)chart.Series.Single().Extended!).ValueColors);
    }

    [TestMethod]
    public void AnUnreadableNumber_GivesWayToOneBehindIt()
    {
        string expected = ChartExText.Space(ChartExText.Series("regionMap"));

        Chart chart = ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series("regionMap", "<cx:dataId/>")), expected);

        Assert.AreEqual(0u, chart.Series.Single().DataBlockId);
    }

    [TestMethod]
    public void NewSettings_AreWritten()
    {
        Chart chart = ChartExText.Load(ChartExText.Space(ChartExText.Series(Column)));
        var binning = (HistogramBinning)chart.Series.Single().Extended!;
        binning.BinWidth = 5;
        binning.Overflow = new BinLimit(BinLimitKind.Value, 50);
        Assert.Contains("<cx:dataId val=\"0\"/><cx:layoutPr><cx:binning overflow=\"50\"><cx:binSize val=\"5\"/></cx:binning></cx:layoutPr></cx:series>", ChartExText.Write(chart));
        binning.Mode = HistogramBinMode.ByCategory;
        Assert.Contains("<cx:layoutPr><cx:aggregation/></cx:layoutPr>", ChartExText.Write(chart));
    }

    [TestMethod]
    public void InnerPointsOfABox_AreShownWhenAbsent_AndHiddenOnesAreWritten()
    {
        Chart chart = ChartExText.Load(ChartExText.Space(ChartExText.Series("boxWhisker")));
        var box = (BoxWhiskerSettings)chart.Series.Single().Extended!;
        Assert.IsTrue(box.ShowInnerPoints);
        Assert.DoesNotContain("visibility", ChartExText.Write(chart));

        box.ShowInnerPoints = false;
        Assert.Contains("<cx:visibility nonoutliers=\"0\"/>", ChartExText.Write(chart));
        Assert.IsFalse(new BoxWhiskerSettings().ShowInnerPoints);
    }

    [TestMethod]
    public void AutomaticBins_AreWritten_AndMissingOnesStayMissing()
    {
        Chart chart = ChartExText.Load(ChartExText.Space(ChartExText.Series(Column)));
        var binning = (HistogramBinning)chart.Series.Single().Extended!;
        Assert.IsTrue(binning.IsUnbinned);
        Assert.DoesNotContain("layoutPr", ChartExText.Write(chart));
        Assert.DoesNotContain("layoutPr", ChartExText.Write(new ChartCloner().Clone(chart)));

        binning.Mode = HistogramBinMode.Automatic;
        Assert.IsFalse(binning.IsUnbinned);
        Assert.Contains("<cx:layoutPr><cx:binning/></cx:layoutPr>", ChartExText.Write(chart));
        Assert.IsFalse(new HistogramBinning().IsUnbinned);
    }

    [TestMethod]
    public void ACopyOfTheChart_IsWrittenTheSame()
    {
        string space = ChartExText.Space(
            ChartExText.Series(Column, after: "<cx:layoutPr><cx:binning intervalClosed=\"r\"/></cx:layoutPr><cx:axisId val=\"0\"/><cx:axisId val=\"1\"/>") + "<cx:series layoutId=\"paretoLine\" ownerIdx=\"0\"><cx:axisId val=\"1\"/></cx:series>", axes: ChartExText.Axes);
        Assert.AreEqual(space, ChartExText.Write(new ChartCloner().Clone(ChartExText.Load(space))));
    }
}
