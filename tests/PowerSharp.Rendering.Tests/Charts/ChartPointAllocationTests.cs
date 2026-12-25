// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Benchmarks.Charts;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>What a point of a line or scatter chart costs (T17.29.01). Allocations are the same on every machine, so they are asserted.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-CHR-010")]
[DoNotParallelize]
public sealed class ChartPointAllocationTests
{
    public TestContext TestContext { get; set; } = null!;

    // A symbol is a transformation, a fill, a line and the end of the transformation: 4 commands of 16 bytes with bounds of 16 bytes and a matrix of 24 bytes, 152 bytes in the display list, and 9 bytes in the path of the
    // line. The layout that is kept has the numbers of the point (16 bytes for X and Y), its state and its place (20 bytes). Lists that grow by doubling, or an object for each point, take more than what is left.
    [TestMethod]
    public void Scatter_AllocatesOnlyWhatThePictureKeeps()
    {
        double bytes = ChartAllocationBenchmarks.BytesPerPoint(runs: 2);

        TestContext.WriteLine(bytes.ToString(CultureInfo.InvariantCulture));
        Assert.IsLessThan(250.0, bytes);
    }

    // Without symbols a point is 9 bytes of the path beside the layout: its numbers, its range (16 bytes) and its place.
    [TestMethod]
    public void Line_AllocatesNoObjectForAPoint()
    {
        _ = Allocate(500);
        double bytes = (Allocate(8000) - Allocate(4000)) / 4000.0;

        TestContext.WriteLine(bytes.ToString(CultureInfo.InvariantCulture));
        Assert.IsLessThan(150.0, bytes);

        static long Allocate(int points)
        {
            using var deck = new ChartTestDeck();
            LineChartGroup group = Families.FamilyTestChart.Add(deck, new LineChartGroup(is3D: false));
            _ = Families.FamilyTestChart.AddSeries(group, null, 10, [.. Enumerable.Range(0, points).Select(static i => (double?)(i % 10))]);
            Families.FamilyTestChart.HideMarkers(group);
            _ = deck.Build();
            long before = GC.GetAllocatedBytesForCurrentThread();
            _ = deck.Build();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [TestMethod]
    public void LongestLabels_AreThoseOfTheSortedList()
    {
        var random = new Random(7);
        foreach (int lengths in (int[])[1, 3, 12, 40])
        {
            string[] labels = [.. Enumerable.Range(0, 3000).Select(_ => new string((char)('a' + random.Next(20)), 1 + random.Next(lengths)) + random.Next(lengths * 9))];
            IEnumerable<string> expected = labels.Distinct(StringComparer.Ordinal).OrderByDescending(static label => label.Length).Take(256);

            CollectionAssert.AreEqual(expected.ToArray(), CategoryLabelFitter.GetLongest(labels).ToArray());
        }
    }
}
