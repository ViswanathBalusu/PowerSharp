// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>The marks of the parts of a chart (T17.24.05, FR-CHR-173, FR-AIX-177).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-173")]
[Requirement("FR-AIX-177")]
public sealed class ChartMarkProviderTests
{
    [TestMethod]
    public void Parts_AreInTheOrderOfTheSpec()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2, points: 2);
        _ = chart.SetTitle("Sales");
        _ = chart.ShowLegend(LegendPosition.Right);

        Assert.AreEqual(
            "/plotArea /title /legend /legend/legendEntry:0 /legend/legendEntry:1 /axis:category /axis:value /series:0 /series:1 /series:0/point:0 /series:0/point:1 /series:1/point:0 /series:1/point:1",
            string.Join(' ', Marks(deck, chart).Select(static mark => mark.Part)));
    }

    [TestMethod]
    public void Points_AreMarkedUpToTheLimit_InSeriesOrder()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3, points: 10);

        string[] all = [.. Marks(deck, chart).Select(static mark => mark.Part).Where(static part => part.Contains("/point:"))];
        string[] few = [.. Marks(deck, chart, 3).Select(static mark => mark.Part).Where(static part => part.Contains("/point:"))];

        Assert.HasCount(24, all);
        Assert.AreEqual("/series:2/point:3", all[^1]);
        Assert.AreEqual("/series:0/point:0 /series:0/point:1 /series:0/point:2", string.Join(' ', few));
        Assert.IsFalse(Marks(deck, chart, 0).Any(static mark => mark.Part.Contains("/point:")));
    }

    // The chart is at (100, 50) on the slide, and one pixel is one point.
    [TestMethod]
    public void Bounds_AreTheBoxesOfTheLayout()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 1, points: 2);
        ChartLayout layout = deck.GetLayout(chart);

        PixelBounds bar = Marks(deck, chart).Single(static mark => mark.Part == "/series:0/point:1").Entry.Bounds;
        ChartBox box = layout.Series[0].Points[1].Bounds;

        Assert.AreEqual(100 + box.X.ToPoints(), bar.X, 1);
        Assert.AreEqual(50 + box.Y.ToPoints(), bar.Y, 1);
        Assert.AreEqual(box.Width.ToPoints(), bar.Width, 2);
        Assert.AreEqual(box.Height.ToPoints(), bar.Height, 2);
    }

    [TestMethod]
    public void WhatIsNotDrawn_HasNoMark()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 1, points: 3);
        chart.PlotArea.Axes.Single(static axis => axis.Kind == AxisKind.Value).IsDeleted = true;
        chart.Series[0].Values.SetContent(ChartTestDeck.Numbers(1, null, 3));

        string[] parts = [.. Marks(deck, chart).Select(static mark => mark.Part)];

        CollectionAssert.DoesNotContain(parts, "/axis:value");
        CollectionAssert.DoesNotContain(parts, "/series:0/point:1");
        CollectionAssert.Contains(parts, "/axis:category");
        CollectionAssert.Contains(parts, "/series:0/point:2");
    }

    [TestMethod]
    public void OtherScopes_HaveNoChartParts()
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns();

        MarkMap map = Render(deck, new VisionRenderOptions { MarkScope = MarkScope.AllShapes });

        Assert.IsTrue(map.Entries.All(static entry => entry.Ref.Steps[^1].Kind == RefStepKind.Shape));
    }

    private static MarkMap Render(ChartTestDeck deck, VisionRenderOptions options)
    {
        return VisionRenderer.Render(deck.Slide, options with { MaxLongEdge = 960 }, deck.Fonts, default).Marks;
    }

    private static List<(string Part, MarkMapEntry Entry)> Marks(ChartTestDeck deck, Chart chart, int? maxPoints = null)
    {
        var options = new VisionRenderOptions { MarkScope = MarkScope.ChartElements };
        string prefix = ElementRef.Of(chart).ToString();
        return [.. Render(deck, maxPoints is { } most ? options with { MaxPointMarks = most } : options).Entries.Select(entry => (entry.Ref.ToString()[prefix.Length..], entry))];
    }
}
