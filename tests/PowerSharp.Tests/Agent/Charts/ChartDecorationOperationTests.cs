// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-428")]
public sealed class ChartDecorationOperationTests
{
    [TestMethod]
    public void SetChartLines_ShowsUpDownBars()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package(ChartType.Line));

        ApplyResult result = ChartOps.Apply(deck, """{ "op": "setChartLines", "target": "@", "highLowLines": true, "upDownBars": { "gapWidth": 80, "upFill": "accent1" } }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        var group = (LineChartGroup)ChartOps.ChartOf(deck).PlotArea.Groups[0];
        Assert.IsNotNull(group.HighLowLines);
        Assert.AreEqual(80, group.UpDownBars!.GapWidth);
        Assert.IsNotNull(group.UpDownBars.UpBars.Fill);
    }

    [TestMethod]
    public void Decorations_RefuseWhatDoesNotFit()
    {
        _ = ChartOps.Refused("""{ "op": "setChartLines", "target": "@", "dropLines": true }""", "PSA1606", "/dropLines");
        _ = ChartOps.Refused("""{ "op": "setView3D", "target": "@", "rotX": 10 }""", "PSA1606", "/target");
        _ = ChartOps.Refused("""{ "op": "setView3D", "target": "@", "rotX": 100 }""", "PSA3806", "/rotX", ChartType.ClusteredColumn3D);
        _ = ChartOps.Refused("""{ "op": "addTrendline", "target": "@/series:0", "type": "linear", "order": 3 }""", "PSA3806", "/order");
        _ = ChartOps.Refused("""{ "op": "setChartOptions", "target": "@", "holeSize": 50 }""", "PSA1606", "/holeSize");
        _ = ChartOps.Refused("""{ "op": "setChartLayout", "target": "@/plotArea", "layout": { "x": 2 } }""", "PSA1614", "/layout");
    }
}
