// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Texts of extended chart parts, written by hand from the schema of [MS-ODRAWXML].</summary>
internal static class ChartExText
{
    /// <summary>A data block with two categories and two numbers.</summary>
    public const string Data = "<cx:data id=\"0\"><cx:strDim type=\"cat\"><cx:f>Sheet1!$A$2:$A$3</cx:f><cx:lvl ptCount=\"2\"><cx:pt idx=\"0\">a</cx:pt><cx:pt idx=\"1\">b</cx:pt></cx:lvl></cx:strDim>"
        + "<cx:numDim type=\"val\"><cx:f>Sheet1!$B$2:$B$3</cx:f><cx:lvl ptCount=\"2\" formatCode=\"General\"><cx:pt idx=\"0\">1</cx:pt><cx:pt idx=\"1\">2.5</cx:pt></cx:lvl></cx:numDim></cx:data>";

    /// <summary>A category axis 0 and a value axis 1.</summary>
    public const string Axes = "<cx:axis id=\"0\"><cx:catScaling/><cx:tickLabels/></cx:axis><cx:axis id=\"1\"><cx:valScaling/><cx:tickLabels/></cx:axis>";

    /// <summary>Gets a chart space without the declarations of its namespaces.</summary>
    public static string Space(string series, string? data = null, string axes = "", string title = "", string legend = "", string tail = "", string surface = "")
    {
        return "<cx:chartSpace><cx:chartData>" + (data ?? Data) + "</cx:chartData><cx:chart>" + title + "<cx:plotArea><cx:plotAreaRegion>" + surface + series + "</cx:plotAreaRegion>" + axes + "</cx:plotArea>" + legend + "</cx:chart>" + tail + "</cx:chartSpace>";
    }

    /// <summary>Gets a series with the data block 0.</summary>
    public static string Series(string layout, string before = "", string after = "", string attributes = "")
    {
        return "<cx:series layoutId=\"" + layout + "\"" + attributes + ">" + before + "<cx:dataId val=\"0\"/>" + after + "</cx:series>";
    }

    /// <summary>Makes a deck with the chart.</summary>
    public static ChartDeck Deck(string space)
    {
        var deck = ChartDeck.Extended();
        deck.Xml = "<cx:chartSpace xmlns:cx=\"" + ChartDeck.Cx + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\" xmlns:x=\"urn:test:x\"" + space["<cx:chartSpace".Length..];
        return deck;
    }

    /// <summary>Reads the chart.</summary>
    public static Chart Load(string space)
    {
        return Deck(space).LoadChart();
    }

    /// <summary>Writes the chart, without the declarations of its namespaces.</summary>
    public static string Write(Chart chart)
    {
        return ChartWriting.Plain(XElement.Parse(ChartWriting.Write(chart)));
    }

    /// <summary>Checks that a chart is written as it was read, and gives the chart.</summary>
    public static Chart RoundTrip(string space, string? expected = null)
    {
        Chart chart = Load(space);
        Assert.IsTrue(chart.IsReadable);
        Assert.AreEqual(expected ?? space, Write(chart));
        return chart;
    }
}
