// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-428")]
public sealed class ChartFormatOperationTests
{
    [TestMethod]
    public void SetSeriesFormat_SetsMarkerAndSmoothingOfALine()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package(ChartType.Line));

        ApplyResult result = ChartOps.Apply(deck, """{ "op": "setSeriesFormat", "target": "@/series:0", "marker": { "symbol": "diamond", "size": 9 }, "smooth": true, "line": { "width": "2pt" } }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        ChartSeries series = ChartOps.ChartOf(deck).Series[0];
        Assert.AreEqual(MarkerSymbol.Diamond, series.Marker!.Symbol);
        Assert.AreEqual(9, series.Marker.Size);
        Assert.IsTrue(series.Smooth);
        Assert.IsNotNull(series.Format.Line);
    }

    [TestMethod]
    public void SetSeriesFormat_RefusesWhatTheKindDoesNotHave()
    {
        _ = ChartOps.Refused("""{ "op": "setSeriesFormat", "target": "@/series:0", "smooth": true }""", "PSA1606", "/smooth");
        _ = ChartOps.Refused("""{ "op": "setSeriesFormat", "target": "@/series:0", "explosion": 10 }""", "PSA1606", "/explosion");
        _ = ChartOps.Refused("""{ "op": "setSeriesFormat", "target": "@/series:0", "marker": { "size": 9 } }""", "PSA1606", "/marker");
    }
}
