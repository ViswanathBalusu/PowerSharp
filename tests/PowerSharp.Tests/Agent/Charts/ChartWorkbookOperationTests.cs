// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-429")]
public sealed class ChartWorkbookOperationTests
{
    [TestMethod]
    public void SetWorkbookCells_ShowsInTheChart()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());

        ApplyResult result = ChartOps.Apply(deck, """{ "op": "setWorkbookCells", "target": "@", "anchor": "Sheet1!B2", "values": [ [ 14, { "formula": "=B2*2" } ] ] }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        Assert.AreEqual("North 14,2 / South 28,4", DataCharts.Values(ChartOps.ChartOf(deck)));
    }

    [TestMethod]
    public void SetWorkbookCells_RefusesCircularAndUnreadableInput()
    {
        _ = ChartOps.Refused("""{ "op": "setWorkbookCells", "target": "@", "anchor": "Sheet1!B2", "values": [ [ { "formula": "B2+1" } ] ] }""", "PSA1610", "");
        _ = ChartOps.Refused("""{ "op": "setWorkbookCells", "target": "@", "anchor": "nowhere!!", "values": [ [ 1 ] ] }""", "PSA1611", "");
        _ = ChartOps.Refused("""{ "op": "setWorkbookCells", "target": "@", "anchor": "Sheet1!B2", "values": [ [ { "formula": "SUM(" } ] ] }""", "PSA1609", "");
    }

    [TestMethod]
    public void LinkAndEmbed_MoveTheWorkbookOutAndBack()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());

        ApplyResult linked = ChartOps.Apply(deck, """{ "op": "linkExternalWorkbook", "target": "@", "uri": "data.xlsx" }""");
        Assert.AreEqual(ChartDataSourceKind.ExternalWorkbook, ChartOps.ChartOf(deck).Data.SourceKind, ChartOps.Errors(linked));

        ApplyResult embedded = ChartOps.Apply(deck, """{ "op": "embedWorkbook", "target": "@" }""");
        Assert.AreEqual(ChartDataSourceKind.EmbeddedWorkbook, ChartOps.ChartOf(deck).Data.SourceKind, ChartOps.Errors(embedded));
    }

    [TestMethod]
    public void RefreshChartData_OfTheDeck_WritesTheStaleCaches()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package(prepare: ChartOps.MakeStale));

        ApplyResult result = ChartOps.Apply(deck, """{ "op": "refreshChartData", "target": "deck" }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        Assert.AreEqual(5d, ChartOps.ChartOf(deck).Series[0].Values[0].Number);
    }

    [TestMethod]
    public void WorkbookOperations_RefuseWhatCannotBeDone()
    {
        _ = ChartOps.Refused("""{ "op": "refreshChartData", "target": "@" }""", "PSA1612", "/target", prepare: ChartOps.Link);
        _ = ChartOps.Refused("""{ "op": "linkExternalWorkbook", "target": "@", "uri": " " }""", "PSA1602", "/uri");
    }

    [TestMethod]
    public void ADryRun_ReadsNoWorkbookThatValidationDoesNotNeed()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());

        // Lint runs after the operations and may read cells for its own rules, so it is off here.
        ApplyResult tried = ChartOps.Apply(deck, """{ "op": "setChartTitle", "target": "@", "text": "x" }""", new ApplyOptions(DryRun: true, Lint: false));

        Assert.AreEqual(ApplyStatus.Applied, tried.Status, ChartOps.Errors(tried));
        Assert.IsFalse(ChartOps.ChartOf(deck).Data.IsWorkbookLoaded);
    }
}
