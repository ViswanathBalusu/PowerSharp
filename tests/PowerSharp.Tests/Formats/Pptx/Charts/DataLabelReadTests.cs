// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Data labels of groups, series and points as they are read (table 5.6.2, T16.10.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-052")]
[Requirement("FR-CHM-140")]
[Requirement("FR-CHM-141")]
[Requirement("FR-CHM-142")]
[Requirement("FR-CHM-144")]
public sealed class DataLabelReadTests
{
    [TestMethod]
    public void Everything_IsRead()
    {
        const string Shared = "<c:numFmt formatCode=\"0.0\" sourceLinked=\"1\"/>" + ChartDetails.Fill + "<c:txPr><a:bodyPr/><a:p><a:pPr><a:defRPr b=\"1\"/></a:pPr></a:p></c:txPr><c:dLblPos val=\"inEnd\"/><c:showLegendKey val=\"1\"/><c:showVal val=\"0\"/><c:showCatName val=\"1\"/>"
            + "<c:showSerName val=\"0\"/><c:showPercent val=\"1\"/><c:showBubbleSize val=\"0\"/><c:separator>\n</c:separator>";
        ChartDeck deck = ChartDetails.Deck("pieChart", "<c:dLbls><c:dLbl><c:idx val=\"3\"/><c:layout><c:manualLayout><c:x val=\"0.5\"/><c:y val=\"-0.25\"/></c:manualLayout></c:layout>" + Shared + "</c:dLbl>" + Shared
            + "<c:showLeaderLines val=\"1\"/><c:leaderLines>" + ChartDetails.Fill + "</c:leaderLines></c:dLbls>");
        DataLabelSettings labels = deck.LoadChart().Series[0].DataLabels!;
        AssertShared(labels);
        Assert.IsTrue(labels.ShowLeaderLines);
        Assert.IsTrue(labels.LeaderLines!.Format.IsDeclared);
        DataLabel label = labels.Labels[0];
        AssertShared(label);
        Assert.AreEqual((3, 0.5, -0.25), (label.Index, label.Layout!.X, label.Layout.Y));
        Assert.IsNull(label.Text);
        Assert.AreEqual(string.Empty, deck.Codes);

        static void AssertShared(DataLabelProperties labels)
        {
            Assert.AreEqual((true, false, true, false, true, false), (labels.ShowLegendKey, labels.ShowValue, labels.ShowCategoryName, labels.ShowSeriesName, labels.ShowPercentage, labels.ShowBubbleSize));
            Assert.AreEqual(new AxisNumberFormat("0.0", true), labels.NumberFormat);
            Assert.AreEqual((DataLabelPosition.InsideEnd, "\n", false), (labels.Position, labels.Separator, labels.IsDeleted));
            Assert.IsTrue(labels.Format.IsDeclared && labels.TextFormat.DefaultRun.Bold == true);
        }
    }

    [TestMethod]
    public void PartsWhoseElementIsAbsent_AreShown()
    {
        DataLabelSettings labels = ChartDetails.Deck("barChart", "<c:dLbls/>").LoadChart().Series[0].DataLabels!;
        Assert.IsTrue(labels.ShowLegendKey is true && labels.ShowValue is true && labels.ShowCategoryName is true && labels.ShowSeriesName is true && labels.ShowPercentage is true && labels.ShowBubbleSize is true);
        Assert.IsTrue(labels.NumberFormat is null && labels.Position is null && labels.Separator is null && labels.ShowLeaderLines is null && labels.LeaderLines is null && !labels.IsDeleted);
        Assert.IsEmpty(labels.Labels);
    }

    [TestMethod]
    public void ADeletedSeries_CanHaveALabel()
    {
        DataLabelSettings labels = ChartDetails.Deck("barChart", "<c:dLbls><c:dLbl><c:idx val=\"1\"/><c:showVal val=\"1\"/></c:dLbl><c:dLbl><c:idx val=\"0\"/><c:delete val=\"1\"/></c:dLbl><c:delete val=\"1\"/></c:dLbls>").LoadChart().Series[0].DataLabels!;
        Assert.IsTrue(labels.IsDeleted);
        Assert.AreEqual((0, true), (labels.Labels[0].Index, labels.Labels[0].IsDeleted));
        Assert.AreEqual((1, false, true), (labels.Labels[1].Index, labels.Labels[1].IsDeleted, labels.Labels[1].ShowValue));
    }

    [TestMethod]
    public void ThePointsOfAGroup_AreKept()
    {
        const string Label = "<c:dLbl><c:idx val=\"1\"/><c:delete val=\"1\"/></c:dLbl>";
        Chart chart = ChartDetails.Deck("barChart", string.Empty, after: "<c:dLbls>" + Label + "<c:showVal val=\"1\"/></c:dLbls>").LoadChart();
        Assert.IsTrue(chart.PlotArea.Groups[0].DataLabels!.ShowValue);
        Assert.IsEmpty(chart.PlotArea.Groups[0].DataLabels!.Labels);
        Assert.Contains("<c:dLbls>" + Label, ChartDetails.Write(chart, "barChart"));
    }

    [TestMethod]
    [DataRow("<c:dLbl><c:idx val=\"1\"/></c:dLbl><c:dLbl><c:idx val=\"1\"/><c:delete val=\"1\"/></c:dLbl>", 1, "PS1602")]
    [DataRow("<c:dLbl><c:delete val=\"1\"/></c:dLbl>", 0, "PS1602")]
    [DataRow("<c:dLblPos val=\"up\"/>", 0, "PS1602")]
    [DataRow("<c:numFmt sourceLinked=\"1\"/>", 0, "PS1602")]
    public void Damage_IsReported(string xml, int count, string codes)
    {
        ChartDeck deck = ChartDetails.Deck("barChart", "<c:dLbls>" + xml + "</c:dLbls>");
        DataLabelSettings labels = deck.LoadChart().Series[0].DataLabels!;
        Assert.HasCount(count, labels.Labels);
        Assert.IsTrue(labels.Position is null && labels.NumberFormat is null);
        Assert.AreEqual(codes, deck.Codes);
    }

    [TestMethod]
    public void LeaderLinesOutsideThePieFamily_AreKept()
    {
        Chart chart = ChartDetails.Deck("lineChart", "<c:dLbls>" + ChartDetails.Flags + "<c:showLeaderLines val=\"0\"/></c:dLbls>").LoadChart();
        Assert.IsNull(chart.Series[0].DataLabels!.ShowLeaderLines);
        Assert.AreEqual("<c:dLbls>" + ChartDetails.Flags + "<c:showLeaderLines val=\"0\"/></c:dLbls>", ChartDetails.Write(chart, "dLbls"));
    }
}
