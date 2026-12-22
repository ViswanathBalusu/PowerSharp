// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>What single points of a series declare (table 5.6.1, T16.10.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-050")]
[Requirement("FR-CHM-091")]
[Requirement("FR-CHM-092")]
public sealed class DataPointRoundTripTests
{
    private const string All = "<c:dPt><c:idx val=\"1\"/><c:invertIfNegative val=\"1\"/><c:marker><c:symbol val=\"x\"/></c:marker><c:bubble3D val=\"0\"/><c:explosion val=\"12\"/>" + ChartDetails.Fill
        + "<c:pictureOptions><c:pictureFormat val=\"stack\"/></c:pictureOptions><c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:dPt>";

    [TestMethod]
    public void Everything_ComesBack()
    {
        ChartDeck deck = ChartDetails.Deck("barChart", All);
        Chart chart = deck.LoadChart();
        DataPointFormat point = chart.Series[0].PointFormats[0];
        Assert.AreEqual((1, true, false, 12), (point.Index, point.InvertIfNegative, point.Bubble3D, point.Explosion));
        Assert.AreEqual(MarkerSymbol.X, point.Marker!.Symbol);
        Assert.AreEqual(PictureFormat.Stack, point.PictureOptions!.Format);
        Assert.IsTrue(point.Format.IsDeclared);
        Assert.AreEqual(All, ChartDetails.Write(chart, "dPt"));
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    public void WhatIsAbsent_IsNotDeclared()
    {
        const string Point = "<c:dPt><c:idx val=\"0\"/>" + ChartDetails.Fill + "</c:dPt>";
        Chart chart = ChartDetails.Deck("pieChart", Point).LoadChart();
        DataPointFormat point = chart.Series[0].PointFormats[0];
        Assert.IsTrue(point.InvertIfNegative is null && point.Bubble3D is null && point.Explosion is null && point.Marker is null && point.PictureOptions is null);
        Assert.AreEqual(Point, ChartDetails.Write(chart, "dPt"));
    }

    [TestMethod]
    public void APointWithOnlyAnIndex_IsDropped()
    {
        ChartDeck deck = ChartDetails.Deck("barChart", "<c:dPt><c:idx val=\"3\"/></c:dPt>");
        Chart chart = deck.LoadChart();
        Assert.IsEmpty(chart.Series[0].PointFormats);
        Assert.DoesNotContain("dPt", ChartWriting.Write(chart));
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    public void ARepeatedIndex_KeepsTheFirst()
    {
        ChartDeck deck = ChartDetails.Deck("pieChart", "<c:dPt><c:idx val=\"2\"/><c:explosion val=\"5\"/></c:dPt><c:dPt><c:idx val=\"2\"/><c:explosion val=\"9\"/></c:dPt>");
        Chart chart = deck.LoadChart();
        Assert.HasCount(1, chart.Series[0].PointFormats);
        Assert.AreEqual(5, chart.Series[0].PointFormats[0].Explosion);
        Assert.AreEqual("PS1602", deck.Codes);
    }

    [TestMethod]
    public void Points_AreWrittenInTheOrderOfTheirIndex()
    {
        Chart chart = ChartDetails.Deck("pieChart", "<c:dPt><c:idx val=\"7\"/><c:explosion val=\"7\"/></c:dPt><c:dPt><c:idx val=\"2\"/><c:explosion val=\"2\"/></c:dPt>").LoadChart();
        chart.Series[0].GetOrCreatePointFormat(4).Explosion = 4;
        _ = chart.Series[0].GetOrCreatePointFormat(5);
        Assert.AreEqual(
            "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:dPt><c:idx val=\"2\"/><c:explosion val=\"2\"/></c:dPt><c:dPt><c:idx val=\"4\"/><c:explosion val=\"4\"/></c:dPt><c:dPt><c:idx val=\"7\"/><c:explosion val=\"7\"/></c:dPt></c:ser>",
            ChartDetails.Write(chart, "ser"));
        chart.Series[0].PointFormats[0].Explosion = null;
        Assert.DoesNotContain("<c:idx val=\"2\"/>", ChartWriting.Write(chart));
    }

    [TestMethod]
    public void ASurface_KeepsAPointThatItsSchemaDoesNotHave()
    {
        Chart chart = ChartDetails.Deck("surfaceChart", "<c:dPt><c:idx val=\"1\"/><c:explosion val=\"1\"/></c:dPt>").LoadChart();
        Assert.IsEmpty(chart.Series[0].PointFormats);
        Assert.AreEqual("<c:dPt><c:idx val=\"1\"/><c:explosion val=\"1\"/></c:dPt>", ChartDetails.Write(chart, "dPt"));
    }
}
