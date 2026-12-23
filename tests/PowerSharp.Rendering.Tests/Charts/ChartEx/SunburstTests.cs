// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-123")]
public sealed class SunburstTests
{
    // The plot is 240 points high: with a hole as thick as a ring, two levels have rings of 40 points.
    [TestMethod]
    public void Layout_TwoLevels_HasRingsWithProportionalAngles()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Sunburst, [2, 1, 1], ExtendedTestChart.Level("a,b,"), ExtendedTestChart.Level("X,,Y"));

        ImmutableArray<PieSlice> slices = ExtendedTestChart.LayOut<PlottedHierarchy>(deck, chart).Slices;

        // The nodes are X, a, b and Y, which has nothing below it and stays in the first ring.
        Assert.HasCount(4, slices);
        foreach (PieSlice slice in slices)
        {
            Assert.AreEqual((250.0, 150.0), (slice.CenterX, slice.CenterY));
        }

        AssertSlice(slices, 0, 40, 80, 0, 270);
        AssertSlice(slices, 1, 80, 120, 0, 180);
        AssertSlice(slices, 2, 80, 120, 180, 90);
        AssertSlice(slices, 3, 40, 80, 270, 90);
    }

    [TestMethod]
    public void Divide_ManyBranches_FillTheCircle()
    {
        using var deck = new ChartTestDeck();
        double?[] values = [.. Enumerable.Range(1, 97).Select(static i => (double?)(1 + (i * 37 % 11)))];
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Sunburst, values, [.. Enumerable.Range(1, 97).Select(static i => "L" + i)]);

        ImmutableArray<PieSlice> slices = ExtendedTestChart.LayOut<PlottedHierarchy>(deck, chart).Slices;

        Assert.HasCount(97, slices);
        Assert.AreEqual(Math.Tau, slices.Sum(static slice => slice.Sweep), 1e-9);
        PieSlice[] sorted = [.. slices.OrderBy(static slice => slice.Start)];
        for (int i = 1; i < sorted.Length; i++)
        {
            Assert.AreEqual(sorted[i - 1].End, sorted[i].Start, 1e-9);
            Assert.IsTrue(sorted[i - 1].Sweep >= sorted[i].Sweep - 1e-9, "The largest one is the first one clockwise.");
        }
    }

    [TestMethod]
    public void Draw_Sunburst_FillsEachSegment()
    {
        using var deck = new ChartTestDeck();
        _ = ExtendedTestChart.Add(deck, ChartType.Sunburst, [3, 1], ExtendedTestChart.Level("a,b"));

        string[] items = Families.FamilyTestChart.List(deck.Build());

        Assert.AreEqual(2, items.Count(static item => item.StartsWith("fill ", StringComparison.Ordinal)));
        deck.Sink.AssertNone();
    }

    // Angles are in degrees from 12 o'clock.
    private static void AssertSlice(ImmutableArray<PieSlice> slices, int node, double hole, double radius, double start, double sweep)
    {
        PieSlice slice = slices.Single(slice => slice.Point == node);
        Assert.AreEqual(hole, slice.Hole, 1e-6, "hole " + node);
        Assert.AreEqual(radius, slice.Radius, 1e-6, "radius " + node);
        Assert.AreEqual(start - 90, slice.Start * 180 / Math.PI, 1e-6, "start " + node);
        Assert.AreEqual(sweep, slice.Sweep * 180 / Math.PI, 1e-6, "sweep " + node);
    }
}
