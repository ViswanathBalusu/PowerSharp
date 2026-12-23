// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-426")]
public sealed class ChartLayoutStyleViewTests
{
    [TestMethod]
    public void Layout_AddsLegendAndAxisScales()
    {
        JsonElement view = ChartViewJson.Of(ChartViewJson.Sample(), DetailLevel.Layout);

        Assert.AreEqual("bottom", view.GetProperty("legend").GetProperty("position").GetString());
        Assert.AreEqual(2, view.GetProperty("axes")[1].GetProperty("majorUnit").GetDouble());
        Assert.IsFalse(view.TryGetProperty("style", out _));
    }

    [TestMethod]
    public void Style_AddsTheStyle()
    {
        JsonElement view = ChartViewJson.Of(ChartViewJson.Sample(), DetailLevel.Style);

        Assert.IsTrue(view.TryGetProperty("style", out _));
        Assert.IsFalse(view.TryGetProperty("trendlines", out _));
    }
}
