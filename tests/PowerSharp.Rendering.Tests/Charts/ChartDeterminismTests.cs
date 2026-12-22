// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Charts;

[TestClass]
[TestCategory(PowerSharp.Testing.TestCategories.Determinism)]
public sealed class ChartDeterminismTests
{
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    public void Draw_RandomChart_GivesTheSameListInEveryCultureAndThread(int seed)
    {
        string expected = Draw(seed);

        CultureInfo culture = CultureInfo.CurrentCulture;
        try
        {
            // The tests run without the data of cultures, so this one is made here.
            var other = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            (other.NumberFormat.NumberDecimalSeparator, other.NumberFormat.NegativeSign, other.NumberFormat.PercentSymbol) = (",", "~", "pc");
            CultureInfo.CurrentCulture = other;
            Assert.AreEqual(expected, Draw(seed));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        string[] parallel = new string[4];
        _ = Parallel.For(0, parallel.Length, i => parallel[i] = Draw(seed));
        foreach (string list in parallel)
        {
            Assert.AreEqual(expected, list);
        }
    }

    // Every platform of the build compares with the same committed text.
    [TestMethod]
    public void Draw_WholeFrame_IsTheCommittedList()
    {
        using var deck = new ChartTestDeck();
        Fill(deck, 3);

        TestSceneEnvironment.AssertSnapshot(deck.Build(), "frame");
    }

    [TestMethod]
    public void Draw_Twice_LeavesTheChartAsItIs()
    {
        using var deck = new ChartTestDeck();
        Fill(deck, 7);

        string first = TestSceneEnvironment.Text(deck.Build());
        Assert.AreEqual(first, TestSceneEnvironment.Text(deck.Build()));
    }

    // The list has numbers with a point and no value that is not finite.
    private static string Draw(int seed)
    {
        using var deck = new ChartTestDeck();
        Fill(deck, seed);
        string text = TestSceneEnvironment.Text(deck.Build());
        Assert.DoesNotContain("NaN", text);
        Assert.DoesNotContain("Infinity", text);
        return text;
    }

    private static void Fill(ChartTestDeck deck, int seed)
    {
        // The sequence of a seed is fixed in .NET.
        var random = new Random(seed);
        Chart chart = deck.AddColumns(random.Next(1, 12), random.Next(1, 30), random.Next(20, 700), random.Next(20, 400));
        LegendPosition[] positions = Enum.GetValues<LegendPosition>();
        _ = chart.ShowLegend(positions[random.Next(positions.Length)]);
        _ = chart.SetTitle(new string('w', random.Next(1, 60)));
        if (random.Next(2) == 0)
        {
            _ = chart.PlotArea.ShowDataTable();
        }

        chart.RoundedCorners = random.Next(2) == 0;
        chart.Style = new ChartStyle(random.Next(1, 49));
    }
}
