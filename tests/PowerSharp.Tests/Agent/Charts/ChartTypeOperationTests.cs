// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-431")]
public sealed class ChartTypeOperationTests
{
    [TestMethod]
    public void SetChartType_ChangesTheType()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());

        ApplyResult result = ChartOps.Apply(deck, """{ "op": "setChartType", "target": "@", "type": "line" }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        Assert.AreEqual(ChartType.Line, ChartOps.ChartOf(deck).Type);
    }

    [TestMethod]
    public void SetChartType_WithAWrongName_OffersCloseNames()
    {
        OpError error = ChartOps.Refused("""{ "op": "setChartType", "target": "@", "type": "clusterdColumn" }""", "PSA1601", "/type");

        StringAssert.Contains(error.Hint, "clusteredColumn", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void SetSeriesType_ToAKindThatDoesNotCombine_IsRefused()
    {
        _ = ChartOps.Refused("""{ "op": "setSeriesType", "target": "@/series:0", "type": "pie" }""", "PSA1603", "/type");
    }

    [TestMethod]
    public void SetChartType_ToAnExtendedType_IsRefused()
    {
        _ = ChartOps.Refused("""{ "op": "setChartType", "target": "@", "type": "waterfall" }""", "PSA1617", "/type");
    }
}
