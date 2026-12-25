// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-428")]
public sealed class ChartTextAxisOperationTests
{
    private static Chart Applied(Presentation deck, string operations)
    {
        ApplyResult result = ChartOps.Apply(deck, operations);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        return ChartOps.ChartOf(deck);
    }

    [TestMethod]
    public void SetChartTitle_TakesRunsAndRemoves()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());

        Chart chart = Applied(deck, """{ "op": "setChartTitle", "target": "@", "text": [ { "text": "Sales " }, { "text": "2026", "bold": true } ] }""");

        Assert.AreEqual("Sales 2026", chart.GetEffectiveTitle());
        Run[] runs = [.. chart.Title!.Text!.Rich!.Paragraphs[0].Runs];
        Assert.HasCount(2, runs);
        Assert.IsTrue(runs[1].Properties.Bold);
        Assert.IsNull(Applied(deck, """{ "op": "setChartTitle", "target": "@", "text": null }""").GetEffectiveTitle());
    }

    [TestMethod]
    public void SetAxis_SetsTitleFormatAndGridlines()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());

        Chart chart = Applied(deck, """{ "op": "setAxis", "target": "@/axis:value", "title": "USD", "numberFormat": { "code": "#,##0" }, "majorGridlines": true, "displayUnits": "thousands", "labelRotation": -45 }""");

        ChartAxis axis = chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
        Assert.AreEqual("USD", axis.Title!.GetEffectiveText());
        Assert.AreEqual("#,##0", axis.NumberFormat!.Value.FormatCode);
        Assert.IsNotNull(axis.MajorGridlines);
        Assert.AreEqual(BuiltInDisplayUnit.Thousands, axis.DisplayUnits!.BuiltIn);
        Assert.AreEqual(-45, axis.TickLabelRotation!.Value.Degrees);
    }

    [TestMethod]
    public void SetDataLabels_OnAPoint_WritesItsText()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());

        Chart chart = Applied(deck, """{ "op": "setDataLabels", "target": "@/series:0/point:1", "text": "Best", "position": "outsideEnd" }""");

        DataLabel label = chart.Series[0].DataLabels!.Labels.Single(static item => item.Index == 1);
        Assert.AreEqual("Best", label.Text!.PlainText);
        Assert.AreEqual(DataLabelPosition.OutsideEnd, label.Position);
    }

    [TestMethod]
    public void SetAxis_RefusesWhatDoesNotFit()
    {
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:category", "min": 0 }""", "PSA1606", "/min");
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:value", "min": 5, "max": 1 }""", "PSA3806", "/min");
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:value", "logBase": 1 }""", "PSA3806", "/logBase");
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:value", "numberFormat": { "code": "\"0" } }""", "PSA1608", "/numberFormat/code");
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@", "min": 0 }""", "PSA1607", "/target");
    }

    [TestMethod]
    public void SetDataLabels_RefusesAPositionOfAnotherKind()
    {
        _ = ChartOps.Refused("""{ "op": "setDataLabels", "target": "@", "position": "bestFit" }""", "PSA1613", "/position");
    }
}
