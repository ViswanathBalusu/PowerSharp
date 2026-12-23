// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts;

[TestClass]
public sealed class ChartLimitTests
{
    private static Chart Load(byte[] package, ResourceLimits limits)
    {
        return ChartDeck.FrameOf(Presentation.Load(new MemoryStream(package), new LoadOptions { Limits = limits })).Chart;
    }

    // Two series of two points: North 1, 2 and South 3, 4 over a, b.
    private static byte[] Small()
    {
        return ChartDeck.Save(DataCharts.Small().Presentation!);
    }

    private static void Passes(string name, ResourceLimits limits, Action<Chart> edit)
    {
        Chart chart = Load(Small(), limits);
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => edit(chart));
        Assert.Contains(name, exception.Message);
#pragma warning disable CA1861
        CollectionAssert.AreEqual(new[] { "North", "South" }, chart.PlotArea.Groups.SelectMany(static group => group.Series).Select(static series => series.Name.PlainText).ToArray(), "the edit is taken back");
#pragma warning restore CA1861
    }

    [TestMethod]
    public void OneSeriesTooMany()
    {
        Passes("MaxChartSeries", ResourceLimits.Server with { MaxChartSeries = 2 }, static chart => chart.Data.AddSeries("East", [5, 6]));
    }

    [TestMethod]
    public void OnePointOfADimensionTooMany()
    {
        Passes("MaxChartDimensionPoints", ResourceLimits.Server with { MaxChartDimensionPoints = 2 }, static chart => chart.Data.Categories.Insert(2, "c"));
    }

    [TestMethod]
    public void OnePointOfTheChartTooMany()
    {
        Passes("MaxChartDataPoints", ResourceLimits.Server with { MaxChartDataPoints = 4 }, static chart => chart.Data.AddSeries("East", [5, 6]));
    }

    [TestMethod]
    public void ATextThatIsTooLong()
    {
        Passes("MaxChartCacheTextLength", ResourceLimits.Server with { MaxChartCacheTextLength = 40 }, static chart => chart.Data.AddSeries(new string('x', 41), [5, 6]));
    }

    [TestMethod]
    public void TooManyCategoryLevels()
    {
        Passes("MaxChartHierarchyLevels", ResourceLimits.Server with { MaxChartHierarchyLevels = 1 }, static chart => chart.Data.Categories.Set([["a", "b"], ["g", null]]));
    }

    [TestMethod]
    [DataRow(2, true)]
    [DataRow(1, false)]
    public void AChartOfAFileThatPassesTheLevelsIsNotRead(int limit, bool readable)
    {
        Chart built = DataCharts.Small();
        built.Data.Categories.Set([["a", "b"], ["g", null]]);
        byte[] package = ChartDeck.Save(built.Presentation!);
        Chart treemap = DataCharts.New(ChartType.Treemap);
        byte[] extended = ChartDeck.Save(treemap.Presentation!);
        int levels = treemap.PlotArea.Groups[0].Series[0].Categories.LevelCount;

        // Classic levels are bounded by the points they hold; the level limit is that of an extended chart.
        Assert.IsTrue(Load(package, ResourceLimits.Server).IsReadable);
        Assert.AreEqual(readable, Load(extended, ResourceLimits.Server with { MaxChartHierarchyLevels = levels - 2 + limit }).IsReadable);
    }

    [TestMethod]
    public void AChartOfAFileThatPassesALimitLoadsTheDeckAndKeepsTheChart()
    {
        byte[] package = Small();
        Chart chart = Load(package, ResourceLimits.Server with { MaxChartSeries = 1 });
        Assert.IsFalse(chart.IsReadable);
        Assert.IsTrue(Load(ChartDeck.Save(chart.Presentation!), ResourceLimits.Server).IsReadable);
    }
}