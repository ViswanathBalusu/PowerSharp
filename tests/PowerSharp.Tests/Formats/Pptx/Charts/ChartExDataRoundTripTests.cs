// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The chart space and the data blocks of extended charts (T16.14.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-100")]
[Requirement("SR-CHM-101")]
[Requirement("SR-CHM-102")]
[Requirement("FR-CHM-210")]
[Requirement("FR-CHM-211")]
[Requirement("FR-CHM-212")]
public sealed class ChartExDataRoundTripTests
{
    [TestMethod]
    [DataRow("treemap", ExtendedChartLayout.Treemap, ChartType.Treemap)]
    [DataRow("sunburst", ExtendedChartLayout.Sunburst, ChartType.Sunburst)]
    [DataRow("clusteredColumn", ExtendedChartLayout.Histogram, ChartType.Histogram)]
    [DataRow("boxWhisker", ExtendedChartLayout.BoxWhisker, ChartType.BoxAndWhisker)]
    [DataRow("waterfall", ExtendedChartLayout.Waterfall, ChartType.Waterfall)]
    [DataRow("funnel", ExtendedChartLayout.Funnel, ChartType.Funnel)]
    [DataRow("regionMap", ExtendedChartLayout.RegionMap, ChartType.RegionMap)]
    public void Layouts_HaveTheirDataAndAreWrittenAsTheyWere(string token, ExtendedChartLayout layout, ChartType type)
    {
        Chart chart = ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series(token)));

        ChartSeries series = chart.Series.Single();
        Assert.AreEqual((layout, type, 2), (((ExtendedChartGroup)series.Group).Layout, series.Type, series.PointCount));
        Assert.AreEqual("a b", string.Join(' ', Enumerable.Range(0, 2).Select(index => series.Categories[index].Text)));
        Assert.AreEqual((1d, 2.5), (series.Values[0].Number, series.Values[1].Number));
        Assert.AreEqual("Sheet1!$B$2:$B$3", series.Values.Formula);
        Assert.AreEqual("General", series.Values.FormatCode);
    }

    [TestMethod]
    public void AllPartsOfTheSpace_AreWrittenInTheirOrder()
    {
        const string Tail = "<cx:spPr><a:noFill/></cx:spPr><cx:txPr><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=\"en-US\"/></a:p></cx:txPr>"
            + "<cx:clrMapOvr bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>"
            + "<cx:fmtOvrs><cx:fmtOvr idx=\"0\"/></cx:fmtOvrs><cx:printSettings><cx:pageSetup/></cx:printSettings><cx:extLst><cx:ext uri=\"{A}\"><x:a/></cx:ext></cx:extLst>";
        Chart chart = ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series("waterfall"), tail: Tail));

        Assert.IsNotNull(chart.ColorMapOverride);
        Assert.IsInstanceOfType<PowerSharp.Formatting.NoFill>(chart.Format.Fill);
    }

    [TestMethod]
    public void Hierarchy_HasTheLeavesFirst()
    {
        const string Data = "<cx:data id=\"3\"><cx:strDim type=\"cat\"><cx:f>A1:C3</cx:f><cx:nf>names</cx:nf><cx:lvl ptCount=\"3\" name=\"leaf\"><cx:pt idx=\"0\">x</cx:pt><cx:pt idx=\"2\">z</cx:pt></cx:lvl><cx:lvl ptCount=\"2\"><cx:pt idx=\"0\">X</cx:pt></cx:lvl><cx:lvl ptCount=\"1\"/></cx:strDim>"
            + "<cx:numDim type=\"size\"><cx:f dir=\"row\">D1:D3</cx:f><cx:lvl ptCount=\"3\" formatCode=\"0.0\"><cx:pt idx=\"1\">4</cx:pt></cx:lvl></cx:numDim></cx:data>";
        Chart chart = ChartExText.RoundTrip(ChartExText.Space("<cx:series layoutId=\"treemap\"><cx:dataId val=\"3\"/></cx:series>", Data));

        ChartSeries series = chart.Series.Single();
        Assert.AreEqual((3, 3), (series.Categories.LevelCount, series.Categories.PointCount));
        Assert.AreEqual(("z", "X"), (series.Categories.GetValue(2, 0).Text, series.Categories.GetValue(0, 1).Text));
        Assert.AreEqual(4d, series.Sizes![1].Number);
    }

    [TestMethod]
    public void EveryDimension_IsOneOfTheSeries()
    {
        const string Data = "<cx:data id=\"0\"><cx:numDim type=\"x\"><cx:lvl ptCount=\"1\" formatCode=\"General\"><cx:pt idx=\"0\">1</cx:pt></cx:lvl></cx:numDim><cx:numDim type=\"y\"><cx:lvl ptCount=\"1\" formatCode=\"General\"><cx:pt idx=\"0\">2</cx:pt></cx:lvl></cx:numDim>"
            + "<cx:numDim type=\"size\"><cx:lvl ptCount=\"1\" formatCode=\"General\"><cx:pt idx=\"0\">3</cx:pt></cx:lvl></cx:numDim><cx:strDim type=\"colorStr\"><cx:lvl ptCount=\"1\"><cx:pt idx=\"0\">c</cx:pt></cx:lvl></cx:strDim>"
            + "<cx:strDim type=\"entityId\"><cx:lvl ptCount=\"1\"><cx:pt idx=\"0\">e</cx:pt></cx:lvl></cx:strDim></cx:data>";
        ChartSeries series = ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series("regionMap"), Data)).Series.Single();

        Assert.AreEqual((1d, 2d, 3d), (series.Categories[0].Number, series.Values[0].Number, series.Sizes![0].Number));
        Assert.AreEqual(("c", "e"), (series.ColorValues![0].Text, series.EntityIds![0].Text));
    }

    [TestMethod]
    public void AMissingBlock_IsReportedAndItsNumberIsKept()
    {
        string space = ChartExText.Space("<cx:series layoutId=\"funnel\"><cx:dataId val=\"9\"/></cx:series>");
        ChartDeck deck = ChartExText.Deck(space);
        Chart chart = deck.LoadChart();

        Assert.AreEqual("PS1602", deck.Codes);
        Assert.AreEqual(0, chart.Series.Single().PointCount);
        Assert.AreEqual(space, ChartExText.Write(chart));
    }

    [TestMethod]
    public void AChangedValue_ChangesOnlyItsDimension()
    {
        Chart chart = ChartExText.Load(ChartExText.Space(ChartExText.Series("waterfall")));
        ChartSeries series = chart.Series.Single();
        series.Values.LoadContent(Numbers("Sheet1!$B$2:$B$4", 7));

        string written = ChartExText.Write(chart);
        Assert.AreEqual(
            ChartExText.Space(
                ChartExText.Series("waterfall"),
                ChartExText.Data[..ChartExText.Data.IndexOf("<cx:numDim", System.StringComparison.Ordinal)]
                    + "<cx:numDim type=\"val\"><cx:f>Sheet1!$B$2:$B$4</cx:f><cx:lvl ptCount=\"1\" formatCode=\"General\"><cx:pt idx=\"0\">7</cx:pt></cx:lvl></cx:numDim></cx:data>"),
            written);
    }

    [TestMethod]
    public void ASharedBlock_StaysForTheOtherSeries()
    {
        Chart chart = ChartExText.Load(ChartExText.Space(ChartExText.Series("boxWhisker") + ChartExText.Series("boxWhisker"), ChartExText.Data + "<cx:data id=\"5\"><cx:strDim type=\"cat\"><cx:lvl ptCount=\"0\"/></cx:strDim></cx:data>"));
        chart.Series[1].Values.LoadContent(Numbers("Sheet1!$B$2:$D$2", 7));

        string written = ChartExText.Write(chart);
        Assert.Contains(ChartExText.Data + "<cx:data id=\"5\"><cx:strDim type=\"cat\"><cx:lvl ptCount=\"0\"/></cx:strDim></cx:data><cx:data id=\"6\">", written);
        Assert.Contains("<cx:numDim type=\"val\"><cx:f dir=\"row\">Sheet1!$B$2:$D$2</cx:f><cx:lvl ptCount=\"1\"", written);
        Assert.Contains("<cx:dataId val=\"0\"/></cx:series><cx:series layoutId=\"boxWhisker\"><cx:dataId val=\"6\"/></cx:series>", written);
    }

    [TestMethod]
    public void ABlockOfARemovedSeries_GoesWithIt()
    {
        Chart chart = ChartExText.Load(ChartExText.Space(ChartExText.Series("boxWhisker") + "<cx:series layoutId=\"boxWhisker\"><cx:dataId val=\"1\"/></cx:series>", ChartExText.Data + ChartExText.Data.Replace("id=\"0\"", "id=\"1\"")));
        ChartSeries last = chart.Series[1];
        Assert.IsTrue(last.Group.SeriesList.DetachItem(last));

        Assert.AreEqual(ChartExText.Space(ChartExText.Series("boxWhisker")), ChartExText.Write(chart));
    }

    [TestMethod]
    [DataRow("Sheet1!$A$1:$C$1", true)]
    [DataRow("'a!b'!A1:B1", true)]
    [DataRow("Sheet1!$A$1:$A$3", false)]
    [DataRow("Sheet1!$A$1", false)]
    [DataRow("Sheet1!$A$1:$B$2", false)]
    [DataRow("_xlchart.v1.0", false)]
    [DataRow("(A1:B1,C1)", false)]
    public void ANewFormula_HasTheDirectionOfItsRange(string formula, bool isRow)
    {
        Assert.AreEqual(isRow, PowerSharp.Formats.Pptx.Charts.ChartEx.ChartExDataMapper.IsRow(formula));
    }

    [TestMethod]
    public void AChangedChart_IsSavedAndReadAgain()
    {
        using Presentation presentation = ChartExText.Deck(ChartExText.Space(ChartExText.Series("waterfall"), axes: ChartExText.Axes)).Load();
        Chart chart = ChartDeck.FrameOf(presentation).Chart;
        chart.Format.Fill = new PowerSharp.Formatting.NoFill();
        byte[] saved = ChartDeck.Save(presentation);

        using Presentation again = PageRoundTrip.Load(saved);
        Chart read = ChartDeck.FrameOf(again).Chart;
        Assert.IsTrue(read.IsReadable);
        Assert.IsInstanceOfType<PowerSharp.Formatting.NoFill>(read.Format.Fill);
        Assert.AreEqual(2.5, read.Series.Single().Values[1].Number);
        Assert.AreEqual("chartEx1.xml colors1.xml style1.xml", ChartDeck.Parts(saved, "ppt/charts/"));
    }

    private static ChartValueContent Numbers(string formula, double value)
    {
        var numbers = new NumericValueStore();
        _ = numbers.TryAdd(0, value);
        return ChartValueContent.OfNumbers(formula, null, 1, numbers);
    }
}
