// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

/// <summary>A web with a radius of 100 around (200, 200), and labels of 20 x 12 that are 4.8 pt beyond its corners.</summary>
[TestClass]
public sealed class RadarAxisLayoutTests
{
    private static readonly ChartRect s_web = new(100, 100, 200, 200);

    // The first label is above; another one has the middle of its near side at 104 pt from the middle of the web.
    [TestMethod]
    [DataRow(5, 0, 190.0, 84.0)]
    [DataRow(5, 1, 298.91, 161.86)]
    [DataRow(5, 4, 81.09, 161.86)]
    [DataRow(8, 2, 304.0, 194.0)]
    [DataRow(8, 4, 190.0, 304.0)]
    [DataRow(8, 6, 76.0, 194.0)]
    [DataRow(12, 1, 252.0, 103.93)]
    [DataRow(12, 11, 128.0, 103.93)]
    public void PlaceCategories_AreAroundTheWeb(int count, int index, double x, double y)
    {
        using var deck = new ChartTestDeck();
        ImmutableArray<ChartPlacedText> labels = RadarAxisLayout.PlaceCategories([.. Enumerable.Repeat("abcd", count)], ChartTestDeck.Style(), s_web, deck.NewMeasurer(deck.AddChart()), new ChartLayoutParameters());

        Assert.HasCount(count, labels);
        ChartTestDeck.AssertRect(labels[index].Bounds, x, y, 20, 12);
    }

    [TestMethod]
    public void PlaceValues_AreLeftOfTheFirstSpoke()
    {
        using var deck = new ChartTestDeck();
        ImmutableArray<ChartPlacedText> labels = RadarAxisLayout.PlaceValues([("0", 0, 0), ("50", 0.5, 50)], ChartTestDeck.Style(), s_web, deck.NewMeasurer(deck.AddChart()), new ChartLayoutParameters());

        ChartTestDeck.AssertRect(labels[0].Bounds, 200 - 9.333 - 5, 194, 5, 12);
        ChartTestDeck.AssertRect(labels[1].Bounds, 200 - 9.333 - 10, 144, 10, 12);
    }
}
