// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The data table (table 5.4.6, T16.12.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-036")]
[Requirement("FR-CHM-184")]
public sealed class DataTableRoundTripTests
{
    private static ChartDeck Deck(string xml)
    {
        return new ChartDeck { PlotArea = "<c:barChart>" + ChartDeck.Series + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes + xml };
    }

    [TestMethod]
    public void Everything_ComesBack()
    {
        const string Xml = "<c:dTable><c:showHorzBorder val=\"1\"/><c:showVertBorder val=\"0\"/><c:showOutline val=\"1\"/><c:showKeys val=\"1\"/>" + ChartDetails.Fill
            + "<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr b=\"1\"/></a:pPr></a:p></c:txPr><c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:dTable>";
        Chart chart = Deck(Xml).LoadChart();
        ChartDataTable table = chart.PlotArea.DataTable!;
        Assert.AreEqual((true, false, true, true), (table.ShowHorizontalBorder, table.ShowVerticalBorder, table.ShowOutline, table.ShowLegendKeys));
        Assert.IsTrue(table.Format.IsDeclared && table.TextFormat.DefaultRun.Bold == true);
        Assert.AreEqual(Xml, ChartDetails.Write(chart, "dTable"));
    }

    [TestMethod]
    [DataRow("<c:dTable/>", "1111")]
    [DataRow("<c:dTable><c:showVertBorder val=\"0\"/><c:showKeys/></c:dTable>", "1011")]
    public void Flags_AreTrueWhenAbsentAndWithoutAValue(string xml, string flags)
    {
        Assert.AreEqual(
            "<c:dTable><c:showHorzBorder val=\"" + flags[0] + "\"/><c:showVertBorder val=\"" + flags[1] + "\"/><c:showOutline val=\"" + flags[2] + "\"/><c:showKeys val=\"" + flags[3] + "\"/></c:dTable>",
            ChartDetails.Write(Deck(xml).LoadChart(), "dTable"));
    }
}
