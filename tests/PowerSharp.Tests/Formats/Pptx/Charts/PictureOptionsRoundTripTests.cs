// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>How pictures fill series, points, walls and the floor (table 5.6.1, T16.12.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-051")]
[Requirement("FR-CHM-185")]
public sealed class PictureOptionsRoundTripTests
{
    [TestMethod]
    public void Defaults_AreThoseOfAnEmptyElement()
    {
        ChartDeck deck = ChartDetails.Deck("barChart", "<c:pictureOptions/>");
        Chart chart = deck.LoadChart();
        Assert.AreEqual(new PictureOptions(), chart.Series[0].PictureOptions);
        Assert.AreEqual("<c:pictureOptions/>", ChartDetails.Write(chart, "pictureOptions"));
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    [DataRow("stretch", PictureFormat.Stretch)]
    [DataRow("stack", PictureFormat.Stack)]
    [DataRow("stackScale", PictureFormat.StackScale)]
    public void Everything_ComesBack(string token, PictureFormat format)
    {
        string xml = "<c:pictureOptions><c:applyToFront val=\"1\"/><c:applyToSides val=\"0\"/><c:applyToEnd val=\"0\"/><c:pictureFormat val=\"" + token + "\"/><c:pictureStackUnit val=\"2.5\"/></c:pictureOptions>";
        Chart chart = ChartDetails.Deck("areaChart", xml).LoadChart();
        Assert.AreEqual(new PictureOptions { ApplyToSides = false, ApplyToEnd = false, Format = format, StackUnit = 2.5 }, chart.Series[0].PictureOptions);
        Assert.AreEqual(xml, ChartDetails.Write(chart, "pictureOptions"));
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("-3")]
    [DataRow("x")]
    public void AStackUnitThatIsNotPositive_IsOne(string value)
    {
        string xml = "<c:pictureOptions><c:pictureStackUnit val=\"" + value + "\"/></c:pictureOptions>";
        Assert.AreEqual("PS1602", ChartDetails.RoundTrip("barChart", xml, "<c:pictureOptions><c:pictureStackUnit val=\"1\"/></c:pictureOptions>"));
    }

    [TestMethod]
    public void NewOptions_AreWritten()
    {
        Chart chart = ChartDetails.Deck("barChart", string.Empty).LoadChart();
        chart.Series[0].PictureOptions = new PictureOptions { ApplyToFront = false, Format = PictureFormat.StackScale, StackUnit = 4 };
        Assert.AreEqual("<c:pictureOptions><c:applyToFront val=\"0\"/><c:pictureFormat val=\"stackScale\"/><c:pictureStackUnit val=\"4\"/></c:pictureOptions>", ChartDetails.Write(chart, "pictureOptions"));
    }

    [TestMethod]
    public void ABubbleSeries_HasNoneInTheSchema()
    {
        const string Options = "<c:pictureOptions><c:pictureFormat val=\"stack\"/></c:pictureOptions>";
        Chart chart = ChartDetails.Deck("bubbleChart", Options).LoadChart();
        Assert.IsNull(chart.Series[0].PictureOptions);
        Assert.AreEqual(Options, ChartDetails.Write(chart, "pictureOptions"));
    }
}
