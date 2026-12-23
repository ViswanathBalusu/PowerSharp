// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Error bars with fixed and custom amounts (table 5.6.4, T16.12.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-056")]
[Requirement("FR-CHM-162")]
[Requirement("FR-CHM-163")]
public sealed class ErrorBarsRoundTripTests
{
    private const string Fixed = "<c:errBarType val=\"both\"/><c:errValType val=\"fixedVal\"/><c:noEndCap val=\"0\"/><c:val val=\"1\"/>";

    [TestMethod]
    [DataRow("both", ErrorBarType.Both, "fixedVal", ErrorBarValueType.Fixed)]
    [DataRow("minus", ErrorBarType.Minus, "percentage", ErrorBarValueType.Percentage)]
    [DataRow("plus", ErrorBarType.Plus, "stdDev", ErrorBarValueType.StandardDeviation)]
    [DataRow("plus", ErrorBarType.Plus, "stdErr", ErrorBarValueType.StandardError)]
    public void Amounts(string typeToken, ErrorBarType type, string valueToken, ErrorBarValueType valueType)
    {
        string xml = "<c:errBars><c:errBarType val=\"" + typeToken + "\"/><c:errValType val=\"" + valueToken + "\"/><c:noEndCap val=\"1\"/><c:val val=\"2.5\"/>" + ChartDetails.Fill + "<c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:errBars>";
        ChartDeck deck = ChartDetails.Deck("lineChart", xml);
        Chart chart = deck.LoadChart();
        ErrorBars bars = chart.Series[0].ErrorBars[0];
        Assert.AreEqual((ErrorBarDirection.Y, type, valueType, 2.5, true), (bars.Direction, bars.Type, bars.ValueType, bars.Value, bars.NoEndCap));
        Assert.AreEqual(xml, ChartDetails.Write(chart, "errBars"));
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    public void CustomAmounts_AreAReferenceOrLiterals()
    {
        const string Xml = "<c:errBars><c:errBarType val=\"both\"/><c:errValType val=\"cust\"/><c:noEndCap val=\"0\"/><c:plus><c:numRef><c:f>Sheet1!$D$2:$D$3</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>1.5</c:v></c:pt></c:numCache></c:numRef></c:plus>"
            + "<c:minus><c:numLit><c:formatCode>0</c:formatCode><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>3</c:v></c:pt></c:numLit></c:minus></c:errBars>";
        Chart chart = ChartDetails.Deck("barChart", Xml).LoadChart();
        ErrorBars bars = chart.Series[0].ErrorBars[0];
        Assert.AreEqual("Sheet1!$D$2:$D$3", bars.Plus!.Formula);
        Assert.AreEqual((2, 1.5), (bars.Plus.PointCount, bars.Plus[0].Number));
        Assert.AreEqual((ChartValueSource.NumberLiterals, 3.0), (bars.Minus!.Source, bars.Minus[0].Number));
        Assert.AreEqual(Xml, ChartDetails.Write(chart, "errBars"));
    }

    [TestMethod]
    [DataRow("barChart", "")]
    [DataRow("lineChart", "")]
    [DataRow("areaChart", "<c:errDir val=\"y\"/>")]
    [DataRow("scatterChart", "<c:errDir val=\"y\"/>")]
    [DataRow("bubbleChart", "<c:errDir val=\"y\"/>")]
    public void TheDirection_IsWrittenWhereOfficeWritesIt(string group, string direction)
    {
        Assert.AreEqual(string.Empty, ChartDetails.RoundTrip(group, "<c:errBars>" + Fixed + "</c:errBars>", "<c:errBars>" + direction + Fixed + "</c:errBars>"));
        Assert.AreEqual(string.Empty, ChartDetails.RoundTrip(group, "<c:errBars><c:errDir val=\"y\"/>" + Fixed + "</c:errBars>"));
    }

    [TestMethod]
    public void AScatterSeries_HasOneForEachDirection()
    {
        const string Xml = "<c:errBars><c:errDir val=\"x\"/>" + Fixed + "</c:errBars><c:errBars><c:errDir val=\"y\"/>" + Fixed + "</c:errBars>";
        ChartDeck deck = ChartDetails.Deck("scatterChart", Xml);
        Chart chart = deck.LoadChart();
        Assert.HasCount(2, chart.Series[0].ErrorBars);
        Assert.Contains(Xml, ChartDetails.Write(chart, "ser"));
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    public void ASecondOneOfADirection_IsKept()
    {
        const string Xml = "<c:errBars>" + Fixed + "</c:errBars><c:errBars><c:errBarType val=\"plus\"/><c:errValType val=\"stdErr\"/><c:noEndCap val=\"0\"/><c:val val=\"0\"/></c:errBars>";
        ChartDeck deck = ChartDetails.Deck("barChart", Xml);
        Chart chart = deck.LoadChart();
        Assert.HasCount(1, chart.Series[0].ErrorBars);
        Assert.AreEqual(ErrorBarValueType.Fixed, chart.Series[0].ErrorBars[0].ValueType);
        Assert.Contains(Xml, ChartDetails.Write(chart, "ser"));
        Assert.AreEqual("PS1602", deck.Codes);
    }

    [TestMethod]
    public void TheStandardError_HasNoAmount()
    {
        Assert.AreEqual(string.Empty, ChartDetails.RoundTrip("barChart", "<c:errBars><c:errBarType val=\"minus\"/><c:errValType val=\"stdErr\"/><c:noEndCap val=\"0\"/></c:errBars>"));
    }

    [TestMethod]
    public void ANegativeAmount_IsZero()
    {
        Assert.AreEqual("PS1602", ChartDetails.RoundTrip("barChart", "<c:errBars><c:errBarType val=\"both\"/><c:errValType val=\"fixedVal\"/><c:noEndCap val=\"0\"/><c:val val=\"-1\"/></c:errBars>", "<c:errBars><c:errBarType val=\"both\"/><c:errValType val=\"fixedVal\"/><c:noEndCap val=\"0\"/><c:val val=\"0\"/></c:errBars>"));
    }

    [TestMethod]
    public void NewErrorBars_AreWritten()
    {
        Chart chart = ChartDetails.Deck("scatterChart", string.Empty).LoadChart();
        _ = chart.Series[0].SetErrorBars(ErrorBarDirection.X, ErrorBarValueType.Percentage, 5);
        Assert.AreEqual("<c:errBars><c:errDir val=\"x\"/><c:errBarType val=\"both\"/><c:errValType val=\"percentage\"/><c:noEndCap val=\"0\"/><c:val val=\"5\"/></c:errBars>", ChartDetails.Write(chart, "errBars"));
    }
}
