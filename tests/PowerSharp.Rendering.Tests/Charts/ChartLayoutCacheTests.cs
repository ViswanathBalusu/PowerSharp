// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>T17.22.04 (FR-CHR-154).</summary>
[TestClass]
public sealed class ChartLayoutCacheTests
{
    [TestMethod]
    public void Get_Unchanged_IsTheSameLayout()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();

        ChartLayout first = deck.GetLayout(chart);

        Assert.AreSame(first, deck.GetLayout(chart));
        Assert.AreSame(first, deck.GetLayout(chart, new ChartLayoutOptions()));
        Assert.AreEqual(deck.Presentation.Version, first.ModelVersion);

        // Another selection has a layout of its own, made from the same drawing.
        ChartLayout noPoints = deck.GetLayout(chart, new ChartLayoutOptions { IncludePoints = false });
        Assert.AreNotSame(first, noPoints);
        Assert.AreSame(first.Run, noPoints.Run);
    }

    [TestMethod]
    public void Get_AfterAnEdit_IsNew()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        ChartLayout first = deck.GetLayout(chart);
        double before = first.Axes[1].Scale.Maximum;

        chart.Series[0].Values.SetContent(ChartTestDeck.Numbers(1, 2, 30));
        ChartLayout second = deck.GetLayout(chart);

        Assert.AreNotSame(first, second);
        Assert.IsGreaterThan(first.ModelVersion, second.ModelVersion);
        Assert.IsGreaterThan(29, second.Axes[1].Scale.Maximum);
        Assert.AreEqual(before, first.Axes[1].Scale.Maximum);
    }

    [TestMethod]
    public void Get_OtherParametersOrTexts_AreKeptApart()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        ChartLayout first = deck.GetLayout(chart);

        ChartLayout other = deck.GetLayout(chart, new ChartLayoutOptions { Parameters = ChartRenderParameters.Default with { } });

        Assert.AreNotSame(first, other);
        Assert.AreEqual(first.PlotAreaInner, other.PlotAreaInner);
        Assert.AreSame(first, deck.GetLayout(chart));
    }

    [TestMethod]
    public void Get_FromEightThreads_IsOneLayoutInTheEnd()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3, points: 20);
        var layouts = new ChartLayout[8];

        _ = Parallel.For(0, layouts.Length, new ParallelOptions { MaxDegreeOfParallelism = layouts.Length }, i => layouts[i] = deck.GetLayout(chart));

        Assert.IsTrue(layouts.All(layout => layout.PlotAreaInner == layouts[0].PlotAreaInner && layout.Series[2].Points[19].Bounds == layouts[0].Series[2].Points[19].Bounds));
        ChartLayout kept = deck.GetLayout(chart);
        CollectionAssert.Contains(layouts, kept);
        Assert.AreSame(kept, deck.GetLayout(chart));
    }

    [TestMethod]
    public void GetFonts_SameOptions_AreOpenedOnce()
    {
        var options = new Primitives.Fonts.FontOptions();

        Assert.AreSame(ChartLayoutCache.GetFonts(null, null), ChartLayoutCache.GetFonts(Primitives.Fonts.FontOptions.Default, null));
        Assert.AreSame(ChartLayoutCache.GetFonts(options, null), ChartLayoutCache.GetFonts(options, null));
    }
}
