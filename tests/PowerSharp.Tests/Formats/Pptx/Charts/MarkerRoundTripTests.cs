// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The markers of series and points (table 5.6.1, T16.10.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-051")]
[Requirement("FR-CHM-180")]
[Requirement("FR-CHM-181")]
public sealed class MarkerRoundTripTests
{
    [TestMethod]
    [DataRow("auto", MarkerSymbol.Auto)]
    [DataRow("circle", MarkerSymbol.Circle)]
    [DataRow("dash", MarkerSymbol.Dash)]
    [DataRow("diamond", MarkerSymbol.Diamond)]
    [DataRow("dot", MarkerSymbol.Dot)]
    [DataRow("none", MarkerSymbol.None)]
    [DataRow("picture", MarkerSymbol.Picture)]
    [DataRow("plus", MarkerSymbol.Plus)]
    [DataRow("square", MarkerSymbol.Square)]
    [DataRow("star", MarkerSymbol.Star)]
    [DataRow("triangle", MarkerSymbol.Triangle)]
    [DataRow("x", MarkerSymbol.X)]
    public void Symbols(string token, MarkerSymbol symbol)
    {
        string xml = "<c:marker><c:symbol val=\"" + token + "\"/></c:marker>";
        Chart chart = ChartDetails.Deck("lineChart", xml).LoadChart();
        Assert.AreEqual(symbol, chart.Series[0].Marker!.Symbol);
        Assert.IsNull(chart.Series[0].Marker!.Size);
        Assert.AreEqual(xml, ChartDetails.Write(chart, "marker"));
    }

    [TestMethod]
    [DataRow("<c:size val=\"2\"/>", 2, "")]
    [DataRow("<c:size val=\"72\"/>", 72, "")]
    [DataRow("<c:size val=\"1\"/>", 2, "PS1602")]
    [DataRow("<c:size val=\"100\"/>", 72, "PS1602")]
    [DataRow("<c:size/>", 5, "")]
    public void Sizes(string xml, int size, string codes)
    {
        ChartDeck deck = ChartDetails.Deck("radarChart", "<c:marker>" + xml + "</c:marker>");
        Chart chart = deck.LoadChart();
        Assert.AreEqual((MarkerSymbol.Auto, size), (chart.Series[0].Marker!.Symbol, chart.Series[0].Marker!.Size));
        Assert.AreEqual("<c:marker><c:size val=\"" + size + "\"/></c:marker>", ChartDetails.Write(chart, "marker"));
        Assert.AreEqual(codes, deck.Codes);
    }

    [TestMethod]
    [DataRow("<c:marker/>")]
    [DataRow("<c:marker><c:symbol val=\"square\"/><c:size val=\"9\"/><c:spPr><a:noFill/></c:spPr><c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:marker>")]
    public void AMarker_ComesBack(string xml)
    {
        Assert.AreEqual(string.Empty, ChartDetails.RoundTrip("radarChart", xml));
    }

    [TestMethod]
    public void TheMarkerOfTheGroup_IsAnotherElement()
    {
        Chart chart = ChartDetails.Deck("lineChart", "<c:marker><c:symbol val=\"dot\"/></c:marker>", "<c:grouping val=\"standard\"/>", "<c:marker val=\"0\"/>").LoadChart();
        Assert.IsFalse(((LineChartGroup)chart.PlotArea.Groups[0]).ShowMarkers);
        Assert.AreEqual(MarkerSymbol.Dot, chart.Series[0].Marker!.Symbol);
        string xml = ChartDetails.Write(chart, "lineChart");
        Assert.Contains("<c:marker><c:symbol val=\"dot\"/></c:marker>", xml);
        Assert.Contains("</c:ser><c:marker val=\"0\"/>", xml);
    }

    [TestMethod]
    public void ANewMarker_IsWritten()
    {
        Chart chart = ChartDetails.Deck("lineChart", string.Empty).LoadChart();
        Marker marker = chart.Series[0].GetOrCreateMarker();
        marker.Symbol = MarkerSymbol.Star;
        marker.Size = 11;
        Assert.AreEqual("<c:marker><c:symbol val=\"star\"/><c:size val=\"11\"/></c:marker>", ChartDetails.Write(chart, "marker"));
    }
}
