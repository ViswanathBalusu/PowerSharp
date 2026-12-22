// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The extensions of Office 2013 in series and references (T16.11.04).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-CHM-082")]
public sealed class C15SeriesExtensionTests
{
    private const string Head = "<c:ext uri=\"" + ChartExtensionUris.Filtering + "\">";
    private const string Exceptions = "<c15:filteredSeriesTitle><c15:tx><c:v>S</c:v></c15:tx></c15:filteredSeriesTitle><c15:filteredCategoryTitle><c15:cat/></c15:filteredCategoryTitle>"
        + "<c15:categoryFilterExceptions><c15:categoryFilterException><c15:sqref>Sheet1!$B$3</c15:sqref></c15:categoryFilterException></c15:categoryFilterExceptions>";

    private const string Full = "<c:extLst>" + Head + "<c15:fullRef><c15:sqref>Sheet1!$B$2:$B$9</c15:sqref></c15:fullRef><c15:levelRef><c15:sqref>Sheet1!$A$2:$A$9</c15:sqref></c15:levelRef>"
        + "<c15:formulaRef><c15:sqref>Sheet1!$B$2</c15:sqref></c15:formulaRef></c:ext></c:extLst>";

    [TestMethod]
    public void FilterExceptions_ArePreserved()
    {
        string series = "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:invertIfNegative val=\"0\"/><c:extLst>" + Head + Exceptions + "</c:ext></c:extLst></c:ser>";
        Assert.AreEqual(series, ChartWriting.Element(ChartWriting.Write(Load(series)), "ser"));
    }

    [TestMethod]
    public void TheRangeOfTheLabels_IsReadAndWritten()
    {
        const string Range = "<c:extLst>" + Head + "<c15:datalabelsRange><c15:f>Sheet1!$G$2:$G$3</c15:f><c15:dlblRangeCache><c:ptCount val=\"2\"/><c:pt idx=\"1\"><c:v>b</c:v></c:pt></c15:dlblRangeCache></c15:datalabelsRange></c:ext></c:extLst>";
        Chart chart = Load("<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:dLbls><c:showVal val=\"1\"/></c:dLbls>" + Range + "</c:ser>");
        ChartValues values = chart.Series[0].DataLabels!.ValueFromCellsRange!;
        Assert.AreEqual((ChartDimension.DataLabelRange, "Sheet1!$G$2:$G$3", 2, "b"), (values.Dimension, values.Formula, values.PointCount, values[1].Text));
        Assert.AreEqual(Range, ChartWriting.Element(ChartWriting.Write(chart), "extLst"));

        chart.Series[0].RemoveDataLabels();
        Assert.IsFalse(ChartWriting.Write(chart).Contains("datalabelsRange", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TheRange_WithoutLabels_IsPreserved()
    {
        const string Range = "<c:ext uri=\"" + ChartExtensionUris.Filtering + "\"><c15:datalabelsRange><c15:f>Sheet1!$G$2:$G$3</c15:f></c15:datalabelsRange></c:ext>";
        Assert.AreEqual(Range, ChartWriting.Element(ChartWriting.Write(Load("<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:extLst>" + Range + "</c:extLst></c:ser>")), "ext"));
    }

    [TestMethod]
    [DataRow("val", "numRef", "<c:numCache><c:formatCode>General</c:formatCode><c:ptCount val=\"0\"/></c:numCache>")]
    [DataRow("cat", "strRef", "<c:strCache><c:ptCount val=\"0\"/></c:strCache>")]
    [DataRow("cat", "multiLvlStrRef", "<c:multiLvlStrCache><c:ptCount val=\"0\"/></c:multiLvlStrCache>")]
    [DataRow("tx", "strRef", "<c:strCache><c:ptCount val=\"0\"/></c:strCache>")]
    public void Ranges_StayWithTheReference_AndGoWhenItIsEdited(string element, string reference, string cache)
    {
        string source = "<c:" + element + "><c:" + reference + "><c:f>Sheet1!$B$2</c:f>" + cache + Full + "</c:" + reference + "></c:" + element + ">";
        Chart chart = Load("<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>" + source + "</c:ser>");
        Assert.AreEqual(source, ChartWriting.Element(ChartWriting.Write(chart), element));

        ChartSeries series = chart.Series[0];
        switch (element)
        {
            case "val":
                series.Values.SetContent(ChartValueContent.OfNumbers("Sheet1!$D$2", "General", 0, new NumericValueStore()));
                break;
            case "cat":
                series.Categories.SetContent(ChartValueContent.OfTexts("Sheet1!$D$2", 0, []));
                break;
            default:
                series.Name.SetLiteral("New");
                break;
        }

        Assert.IsFalse(ChartWriting.Write(chart).Contains("fullRef", StringComparison.Ordinal));
    }

    private static Chart Load(string series)
    {
        return new ChartDeck { PlotArea = "<c:barChart xmlns:c15=\"" + ChartExNamespaces.C15 + "\">" + series + "</c:barChart>" }.LoadChart();
    }
}
