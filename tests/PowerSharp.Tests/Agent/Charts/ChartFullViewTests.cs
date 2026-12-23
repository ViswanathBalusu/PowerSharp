// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-426")]
public sealed class ChartFullViewTests
{
    [TestMethod]
    public void Full_AddsTrendlinesAndTheWorkbook()
    {
        JsonElement view = ChartViewJson.Of(ChartViewJson.Sample(), DetailLevel.Full);

        Assert.AreEqual(1, view.GetProperty("trendlines").GetArrayLength());
        Assert.AreEqual(0, view.GetProperty("workbook").GetProperty("formulaCount").GetInt32());
    }
}
