// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The legend and what its entries declare (table 5.8.2, T16.09.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-071")]
[Requirement("FR-CHM-123")]
[Requirement("FR-CHM-124")]
public sealed class LegendRoundTripTests
{
    private const string Text = "<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr b=\"1\"/></a:pPr></a:p></c:txPr>";
    private const string Two = "<c:barChart><c:ser><c:idx val=\"4\"/><c:order val=\"0\"/></c:ser><c:ser><c:idx val=\"2\"/><c:order val=\"1\"/></c:ser>" + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes;

    private static ChartDeck Deck(string legend, string plotArea = Two)
    {
        return new ChartDeck { Space = "<c:chart><c:plotArea>" + plotArea + "</c:plotArea>" + legend + "</c:chart>" };
    }

    private static string Write(Chart chart)
    {
        return ChartWriting.Element(ChartWriting.Write(chart), "legend");
    }

    [TestMethod]
    [DataRow("b", LegendPosition.Bottom)]
    [DataRow("tr", LegendPosition.TopRight)]
    [DataRow("l", LegendPosition.Left)]
    [DataRow("r", LegendPosition.Right)]
    [DataRow("t", LegendPosition.Top)]
    public void Positions(string token, LegendPosition position)
    {
        string xml = "<c:legend><c:legendPos val=\"" + token + "\"/><c:overlay val=\"0\"/></c:legend>";
        Chart chart = Deck(xml).LoadChart();
        Assert.AreEqual(position, chart.Legend!.Position);
        Assert.AreEqual(xml, Write(chart));
    }

    [TestMethod]
    public void AnEmptyLegend_IsAtTheRight()
    {
        Assert.AreEqual("<c:legend><c:legendPos val=\"r\"/><c:overlay val=\"1\"/></c:legend>", Write(Deck("<c:legend/>").LoadChart()));
    }

    [TestMethod]
    public void Everything_ComesBack()
    {
        const string Legend = "<c:legend><c:legendPos val=\"b\"/><c:legendEntry><c:idx val=\"0\"/><c:delete val=\"1\"/><c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:legendEntry><c:legendEntry><c:idx val=\"1\"/>" + Text
            + "</c:legendEntry><c:layout/><c:overlay val=\"1\"/><c:spPr><a:noFill/></c:spPr>" + Text + "<c:extLst><c:ext uri=\"{b}\"/></c:extLst></c:legend>";
        ChartDeck deck = Deck(Legend);
        Chart chart = deck.LoadChart();
        LegendItem first = chart.Legend!.GetEntries()[0];

        // The entry has the position 0, although its series has the index 4.
        Assert.AreEqual((0, 4, true), (first.EntryIndex, first.SeriesIndex, first.IsDeleted));
        Assert.IsTrue(chart.Legend.Overrides[1].TextFormat!.DefaultRun.Bold);
        Assert.AreEqual(Legend, Write(chart));
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    [DataRow("2", Two, "PS1624")]
    [DataRow("1", Two, "")]
    [DataRow("9", "<c:surfaceChart>" + ChartDeck.Series + ChartDeck.AxisIds + "<c:axId val=\"3\"/></c:surfaceChart>" + ChartDeck.Axes + "<c:serAx><c:axId val=\"3\"/><c:crossAx val=\"2\"/></c:serAx>", "")]
    [DataRow("2", "<c:barChart><c:varyColors val=\"0\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:trendline><c:trendlineType val=\"linear\"/></c:trendline></c:ser>" + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes, "PS1624")]
    [DataRow("1", "<c:barChart><c:varyColors val=\"0\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:trendline><c:trendlineType val=\"linear\"/></c:trendline></c:ser>" + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes, "")]
    public void AnEntryThatTheLegendDoesNotHave_IsKeptAndReported(string index, string plotArea, string codes)
    {
        string xml = "<c:legend><c:legendPos val=\"r\"/><c:legendEntry><c:idx val=\"" + index + "\"/><c:delete val=\"1\"/></c:legendEntry><c:overlay val=\"0\"/></c:legend>";
        ChartDeck deck = Deck(xml, plotArea);
        Chart chart = deck.LoadChart();
        Assert.AreEqual(codes, deck.Codes);
        Assert.AreEqual(xml, Write(chart));
    }

    [TestMethod]
    [DataRow("4", "")]
    [DataRow("5", "PS1624")]
    public void TheBandsOfASurface_ComeFromADeclaredScale(string index, string codes)
    {
        const string Surface = "<c:surfaceChart>" + ChartDeck.Series + ChartDeck.AxisIds + "</c:surfaceChart><c:catAx><c:axId val=\"1\"/><c:crossAx val=\"2\"/></c:catAx>"
            + "<c:valAx><c:axId val=\"2\"/><c:scaling><c:max val=\"9\"/><c:min val=\"0\"/></c:scaling><c:numFmt formatCode=\"0.0\" sourceLinked=\"0\"/><c:crossAx val=\"1\"/><c:majorUnit val=\"2\"/></c:valAx>";
        ChartDeck deck = Deck("<c:legend><c:legendEntry><c:idx val=\"" + index + "\"/><c:delete val=\"1\"/></c:legendEntry></c:legend>", Surface);
        System.Collections.Generic.IReadOnlyList<LegendItem> entries = deck.LoadChart().Legend!.GetEntries();
        Assert.HasCount(5, entries);
        Assert.AreEqual((LegendItemSource.SurfaceBand, "0.0-2.0"), (entries[0].Source, entries[0].Text));
        Assert.AreEqual("8.0-9.0", entries[4].Text);
        Assert.AreEqual(codes, deck.Codes);
    }

    [TestMethod]
    public void Entries_AreWrittenInTheOrderOfTheirIndex()
    {
        Chart chart = Deck("<c:legend><c:legendEntry><c:idx val=\"1\"/><c:delete val=\"1\"/></c:legendEntry></c:legend>").LoadChart();
        chart.Legend!.HideEntry(0);
        chart.Legend.ShowEntry(1);
        Assert.AreEqual(
            "<c:legend><c:legendPos val=\"r\"/><c:legendEntry><c:idx val=\"0\"/><c:delete val=\"1\"/></c:legendEntry><c:legendEntry><c:idx val=\"1\"/><c:delete val=\"0\"/></c:legendEntry><c:overlay val=\"1\"/></c:legend>",
            Write(chart));
    }

    [TestMethod]
    public void ASecondEntryWithTheSameIndex_IsReported()
    {
        const string Entry = "<c:legendEntry><c:idx val=\"0\"/><c:delete val=\"1\"/></c:legendEntry>";
        ChartDeck deck = Deck("<c:legend>" + Entry + Entry + "</c:legend>");
        Assert.HasCount(1, deck.LoadChart().Legend!.Overrides);
        Assert.AreEqual("PS1602", deck.Codes);
    }
}
