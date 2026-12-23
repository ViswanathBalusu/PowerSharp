// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

/// <summary>A depth axis from (0, 90) to (30, 0) for three series, so that each has 30 pt of the height.</summary>
[TestClass]
public sealed class SeriesAxisLayoutTests
{
    [TestMethod]
    public void Place_ThreeSeries_AreInTheMiddleOfTheirSlots()
    {
        ImmutableArray<ChartPlacedText> labels = Place(null, 90);

        ChartTestDeck.AssertItems("S1|S2|S3", labels.Select(static label => label.Text.Input.Text));
        ChartTestDeck.AssertRect(labels[0].Bounds, 5 + 9.275, 75 - 6, 10, 12);
        ChartTestDeck.AssertRect(labels[2].Bounds, 25 + 9.275, 15 - 6, 10, 12);
    }

    // On 18 pt there are 6 for each name of 12.
    [TestMethod]
    [DataRow(2, 90, "S1|S3")]
    [DataRow(1, 18, "S1|S2|S3")]
    [DataRow(null, 18, "S1|S3")]
    public void Place_Skip_LeavesNamesOut(int? skip, int height, string expected)
    {
        ChartTestDeck.AssertItems(expected, Place(skip, height).Select(static label => label.Text.Input.Text));
    }

    private static ImmutableArray<ChartPlacedText> Place(int? skip, float height)
    {
        using var deck = new ChartTestDeck();
        return SeriesAxisLayout.Place(["S1", "S2", "S3"], skip, new(0, height), new(30, 0), ChartTestDeck.Style(), deck.NewMeasurer(deck.AddChart()), new ChartLayoutParameters());
    }
}
