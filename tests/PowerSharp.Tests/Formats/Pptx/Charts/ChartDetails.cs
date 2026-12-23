// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Charts with one group of one series, for the tests of what a series has.</summary>
internal static class ChartDetails
{
    public const string Fill = "<c:spPr><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></c:spPr>";
    public const string Flags = "<c:showLegendKey val=\"0\"/><c:showVal val=\"1\"/><c:showCatName val=\"0\"/><c:showSerName val=\"0\"/><c:showPercent val=\"0\"/><c:showBubbleSize val=\"0\"/>";

    public const string Labels = "<c:dLbls>" + Flags + "</c:dLbls>";
    public const string Trendline = "<c:trendline><c:trendlineType val=\"linear\"/><c:dispRSqr val=\"0\"/><c:dispEq val=\"0\"/></c:trendline>";
    public const string ErrorBars = "<c:errBars><c:errDir val=\"y\"/><c:errBarType val=\"both\"/><c:errValType val=\"fixedVal\"/><c:noEndCap val=\"0\"/><c:val val=\"1\"/></c:errBars>";

    /// <summary>A deck with a group.</summary>
    /// <param name="name">The local name of the group.</param>
    /// <param name="series">What the series has behind its index and order.</param>
    /// <param name="own">What the group has in front of the series.</param>
    /// <param name="after">What the group has behind the series.</param>
    public static ChartDeck Deck(string name, string series, string own = "", string after = "")
    {
        bool hasAxes = name is not ("pieChart" or "pie3DChart" or "doughnutChart" or "ofPieChart");
        string axes = name is "scatterChart" or "bubbleChart" ? ChartDeck.Axes.Replace("catAx", "valAx", System.StringComparison.Ordinal) : ChartDeck.Axes;
        return new ChartDeck
        {
            PlotArea = "<c:" + name + ">" + own + "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>" + series + "</c:ser>" + after + (hasAxes ? ChartDeck.AxisIds + "</c:" + name + ">" + axes : "</c:" + name + ">"),
        };
    }

    /// <summary>Writes the chart and gives the first element with a name.</summary>
    public static string Write(Chart chart, string name)
    {
        return ChartWriting.Element(ChartWriting.Write(chart), name);
    }

    /// <summary>Reads a series with an element, checks that it is written as another one, and gives the codes that were reported.</summary>
    public static string RoundTrip(string group, string xml, string? expected = null)
    {
        ChartDeck deck = Deck(group, xml);
        string name = xml[3..xml.IndexOfAny([' ', '>', '/'])];
        Assert.AreEqual(expected ?? xml, Write(deck.LoadChart(), name));
        return deck.Codes;
    }
}
