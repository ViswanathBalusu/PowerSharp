// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class DoughnutTests
{
    // The rings of the outer radius 120, from the first series inside to the last one outside.
    [TestMethod]
    [DataRow(1, 10, "12:120")]
    [DataRow(2, 10, "12:66|66:120")]
    [DataRow(3, 10, "12:48|48:84|84:120")]
    [DataRow(1, 90, "108:120")]
    [DataRow(2, 90, "108:114|114:120")]
    [DataRow(3, 90, "108:112|112:116|116:120")]
    public void Layout_Rings_HaveOneWidth(int series, int hole, string expected)
    {
        ImmutableArray<PlottedSlices> rings = LayOut(series, hole, static _ => { });

        ChartTestDeck.AssertItems(expected, rings.Select(static ring => FormattableString.Invariant($"{Math.Round(ring.Slices[0].Hole, 3)}:{Math.Round(ring.Slices[0].Radius, 3)}")));

        // Every ring is a full circle of its own values.
        Assert.IsTrue(rings.All(static ring => Math.Abs(ring.Slices.Sum(static slice => slice.Sweep) - Math.Tau) < 1e-9));
    }

    // Only the outer ring explodes, by a part of its outer radius; an inner series changes nothing.
    [TestMethod]
    public void Layout_Explosion_IsForTheOuterRing()
    {
        ImmutableArray<PlottedSlices> outer = LayOut(2, 50, static group => group.Series[1].Explosion = 25);
        Assert.AreEqual("48:72|72:96", string.Join('|', outer.Select(static ring => FormattableString.Invariant($"{ring.Slices[0].Hole}:{ring.Slices[0].Radius}"))));
        Assert.AreEqual(250, outer[0].Slices[0].CenterX);
        Assert.AreEqual(250 + 24, outer[1].Slices[0].CenterX, 0.001);

        ImmutableArray<PlottedSlices> inner = LayOut(2, 50, static group => group.Series[0].Explosion = 25);
        Assert.AreEqual((120.0, 250.0), (inner[1].Slices[0].Radius, inner[0].Slices[0].CenterX));
    }

    [TestMethod]
    public void Draw_OnePoint_IsAFullRing()
    {
        using var deck = new ChartTestDeck();
        DoughnutChartGroup group = FamilyTestChart.AddRound(deck, new DoughnutChartGroup());
        group.HoleSize = 50;
        _ = FamilyTestChart.AddSeries(group, 1, null, 3);

        string item = FamilyTestChart.List(deck.Build()).Single();

        StringAssert.StartsWith(item, "fill 010000 M250,30 C");
        StringAssert.Contains(item, " L250,90 C");
        Assert.AreEqual(8, item.Split('C').Length - 1);
    }

    private static ImmutableArray<PlottedSlices> LayOut(int series, int hole, Action<DoughnutChartGroup> change)
    {
        using var deck = new ChartTestDeck();
        DoughnutChartGroup group = FamilyTestChart.AddRound(deck, new DoughnutChartGroup());
        group.HoleSize = hole;
        for (int i = 0; i < series; i++)
        {
            _ = FamilyTestChart.AddSeries(group, 1, null, 1 + i, 1 + i);
        }

        change(group);
        return (ImmutableArray<PlottedSlices>)FamilyTestChart.LayOut(deck, deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart)!;
    }
}
