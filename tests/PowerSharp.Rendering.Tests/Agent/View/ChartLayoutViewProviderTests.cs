// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.View;

/// <summary><c>chart.layout</c> with and without a layout engine (T17.24.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-170")]
[Requirement("FR-CHR-172")]
public sealed class ChartLayoutViewProviderTests
{
    [TestMethod]
    [DataRow(DetailLevel.Layout)]
    [DataRow(DetailLevel.Full)]
    public void WithoutAnEngine_TheLayoutIsNotAvailable(DetailLevel detail)
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns();

        JsonElement chart = ChartViewDeck.Parse(deck.Presentation.Describe(new DescribeOptions(detail)));

        Assert.IsFalse(chart.GetProperty("layoutAvailable").GetBoolean());
        Assert.IsFalse(chart.TryGetProperty("layout", out _));
    }

    [TestMethod]
    public void WithAnEngine_TheLayoutIsThatOfTheDrawing()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();

        JsonElement view = ChartViewDeck.Describe(deck, DetailLevel.Layout);

        Assert.IsTrue(view.GetProperty("layoutAvailable").GetBoolean());
        JsonElement layout = view.GetProperty("layout");
        Assert.IsTrue(layout.GetProperty("converged").GetBoolean());
        Rendering.Charts.ChartBox inner = deck.GetLayout(chart).PlotAreaInner;
        JsonElement box = layout.GetProperty("plotArea").GetProperty("inner");

        // The chart is at (100, 50) points on the slide.
        Assert.AreEqual((100 * 12700) + inner.X.Emu, box.GetProperty("x").GetInt64());
        Assert.AreEqual((50 * 12700) + inner.Y.Emu, box.GetProperty("y").GetInt64());
        Assert.AreEqual(inner.Width.Emu, box.GetProperty("w").GetInt64());
        Assert.AreEqual(inner.Height.Emu, box.GetProperty("h").GetInt64());
    }

    [TestMethod]
    public void LowerLevels_SayNothingAboutTheLayout()
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns();

        JsonElement view = ChartViewDeck.Describe(deck, DetailLevel.Content);

        Assert.IsFalse(view.TryGetProperty("layoutAvailable", out _));
        Assert.IsFalse(view.TryGetProperty("layout", out _));
    }
}
