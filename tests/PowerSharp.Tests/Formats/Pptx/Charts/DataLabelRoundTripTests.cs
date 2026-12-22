// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Data labels as they are written (table 5.6.2, T16.10.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-052")]
[Requirement("SR-CHM-131")]
public sealed class DataLabelRoundTripTests
{
    private const string Off = "<c:showLegendKey val=\"0\"/><c:showVal val=\"0\"/><c:showCatName val=\"0\"/><c:showSerName val=\"0\"/><c:showPercent val=\"0\"/><c:showBubbleSize val=\"0\"/>";

    [TestMethod]
    [DataRow("barChart", "<c:dLbls>" + ChartDetails.Flags + "</c:dLbls>")]
    [DataRow("barChart", "<c:dLbls><c:delete val=\"1\"/></c:dLbls>")]
    [DataRow("barChart", "<c:dLbls><c:delete val=\"0\"/></c:dLbls>")]
    [DataRow("barChart", "<c:dLbls><c:dLbl><c:idx val=\"1\"/><c:delete val=\"1\"/><c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:dLbl><c:delete val=\"1\"/><c:extLst><c:ext uri=\"{b}\"/></c:extLst></c:dLbls>")]
    [DataRow("lineChart", "<c:dLbls><c:dLbl><c:idx val=\"0\"/><c:layout><c:manualLayout><c:x val=\"0.1\"/></c:manualLayout></c:layout><c:tx><c:strRef><c:f>Sheet1!$A$1</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>a</c:v></c:pt></c:strCache></c:strRef></c:tx><c:numFmt formatCode=\"0\" sourceLinked=\"0\"/>" + ChartDetails.Fill
        + "<c:dLblPos val=\"t\"/>" + ChartDetails.Flags + "<c:separator> ; </c:separator></c:dLbl>" + ChartDetails.Fill + "<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr b=\"1\"/></a:pPr></a:p></c:txPr><c:dLblPos val=\"r\"/>" + ChartDetails.Flags + "<c:separator>\n</c:separator></c:dLbls>")]
    [DataRow("doughnutChart", "<c:dLbls>" + Off + "<c:showLeaderLines val=\"1\"/><c:leaderLines>" + ChartDetails.Fill + "</c:leaderLines></c:dLbls>")]
    public void Labels_ComeBack(string group, string xml)
    {
        Assert.AreEqual(string.Empty, ChartDetails.RoundTrip(group, xml));
    }

    [TestMethod]
    public void FlagsThatAreAbsent_AreWrittenWithTheirEffectiveValue()
    {
        Chart chart = ChartDetails.Deck("barChart", "<c:dLbls><c:dLbl><c:idx val=\"0\"/><c:showSerName val=\"1\"/></c:dLbl><c:showVal val=\"0\"/></c:dLbls>", after: "<c:dLbls><c:showVal val=\"1\"/><c:showCatName val=\"1\"/></c:dLbls>").LoadChart();
        Assert.AreEqual(
            "<c:dLbls><c:dLbl><c:idx val=\"0\"/><c:showLegendKey val=\"0\"/><c:showVal val=\"0\"/><c:showCatName val=\"1\"/><c:showSerName val=\"1\"/><c:showPercent val=\"0\"/><c:showBubbleSize val=\"0\"/></c:dLbl>"
            + "<c:showLegendKey val=\"0\"/><c:showVal val=\"0\"/><c:showCatName val=\"1\"/><c:showSerName val=\"0\"/><c:showPercent val=\"0\"/><c:showBubbleSize val=\"0\"/></c:dLbls>",
            ChartDetails.Write(chart, "dLbls"));
    }

    [TestMethod]
    public void Edits_AreWritten()
    {
        Chart chart = ChartDetails.Deck("barChart", "<c:dLbls>" + ChartDetails.Flags + "</c:dLbls>").LoadChart();
        DataLabelSettings labels = chart.Series[0].DataLabels!;
        labels.Separator = "; ";
        labels.NumberFormat = new AxisNumberFormat("#,##0", false);
        labels.GetOrCreateLabel(2).IsDeleted = true;
        labels.GetOrCreateLabel(1).Position = DataLabelPosition.InsideBase;
        Assert.AreEqual(
            "<c:dLbls><c:dLbl><c:idx val=\"1\"/><c:dLblPos val=\"inBase\"/>" + ChartDetails.Flags + "</c:dLbl><c:dLbl><c:idx val=\"2\"/><c:delete val=\"1\"/></c:dLbl><c:numFmt formatCode=\"#,##0\" sourceLinked=\"0\"/>" + ChartDetails.Flags + "<c:separator>; </c:separator></c:dLbls>",
            ChartDetails.Write(chart, "dLbls"));
    }

    [TestMethod]
    public void LabelsThatAreShownAgain_LoseTheElement()
    {
        Chart chart = ChartDetails.Deck("barChart", "<c:dLbls><c:delete val=\"1\"/></c:dLbls>").LoadChart();
        chart.Series[0].DataLabels!.IsDeleted = false;
        chart.Series[0].DataLabels!.ShowValue = true;
        Assert.AreEqual("<c:dLbls>" + ChartDetails.Flags + "</c:dLbls>", ChartDetails.Write(chart, "dLbls"));
    }

    [TestMethod]
    public void NewLabelsOfAGroup_AreWritten()
    {
        Chart chart = ChartDetails.Deck("pieChart", string.Empty).LoadChart();
        DataLabelSettings labels = chart.PlotArea.Groups[0].GetOrCreateDataLabels();
        labels.ShowLeaderLines = false;
        Assert.AreEqual("<c:dLbls>" + Off + "<c:showLeaderLines val=\"0\"/></c:dLbls>", ChartDetails.Write(chart, "dLbls"));
    }
}
