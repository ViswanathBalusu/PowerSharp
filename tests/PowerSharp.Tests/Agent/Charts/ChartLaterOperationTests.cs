// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Model;

namespace PowerSharp.Tests.Agent.Charts;

/// <summary>Styles, data sources, label ranges, refresh modes and the options of extended charts.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-427")]
public sealed class ChartLaterOperationTests
{
    [TestMethod]
    public void SetChartStyle_AsTheTypedCall()
    {
        ChartOps.Same("""{ "op": "setChartStyle", "target": "@", "style": 10, "palette": "Accessible2" }""", static chart => chart.ApplyStyle(new ChartStyle(10), "Accessible2"));
    }

    [TestMethod]
    public void SetChartStyle_RefusesWhatThereIsNot()
    {
        _ = ChartOps.Refused("""{ "op": "setChartStyle", "target": "@", "style": 49 }""", "PSA1620", "/style");
        _ = ChartOps.Refused("""{ "op": "setChartStyle", "target": "@", "palette": "Sunny" }""", "PSA1620", "/palette");
    }

    [TestMethod]
    [DataRow("""{ "op": "setChartData", "target": "@", "csv": "q,North,\"East, far\"\r\nQ1,5,\r\nQ2,6,7" }""")]
    [DataRow("""{ "op": "setChartData", "target": "@", "json": { "value": { "rows": [ { "q": "Q1", "North": 5, "East, far": null }, { "q": "Q2", "North": 6, "East, far": 7 } ] }, "pointer": "/rows" } }""")]
    [DataRow("""{ "op": "setChartData", "target": "@", "json": { "value": { "q": [ "Q1", "Q2" ], "North": [ 5, 6 ], "East, far": [ null, 7 ] } } }""")]
    public void SetChartData_FromASource(string operation)
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());

        ApplyResult result = ChartOps.Apply(deck, operation);

        Chart chart = ChartOps.ChartOf(deck);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        Assert.AreEqual("North|East, far", string.Join('|', chart.Series.Take(2).Select(static series => series.GetEffectiveName())));
        Assert.HasCount(2, chart.Series, "The second series keeps its place and takes the new name.");
        Assert.AreEqual(6d, chart.Series[0].Values[1].Number);
        Assert.AreEqual(ChartValueKind.Blank, chart.Series[1].Values[0].Kind);
        Assert.AreEqual("Q2", chart.Series[0].Categories[1].Text);
    }

    [TestMethod]
    public void SetChartData_FromASource_RemovesExtraSeriesOnRequest()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());

        _ = ChartOps.Apply(deck, """{ "op": "setChartData", "target": "@", "csv": "q,Only\nQ1,1" }""");
        Assert.HasCount(2, ChartOps.ChartOf(deck).Series);

        _ = ChartOps.Apply(deck, """{ "op": "setChartData", "target": "@", "csv": "q,Only\nQ1,1", "removeExtraSeries": true }""");
        Assert.HasCount(1, ChartOps.ChartOf(deck).Series);
    }

    [TestMethod]
    public void SetChartData_FromATable()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        ApplyResult made = ChartOps.Apply(deck, """
            { "op": "addTable", "parent": "slide:256", "name": "Numbers", "bounds": { "x": 0, "y": 0, "width": 3000000, "height": 900000 },
              "data": [ [ "q", "North" ], [ "Q1", "8" ], [ "Q2", "9" ] ] }
            """);
        Assert.AreEqual(ApplyStatus.Applied, made.Status, ChartOps.Errors(made));
        string table = made.Operations[0].Created[0].ToString();

        ApplyResult result = ChartOps.Apply(deck, "{ \"op\": \"setChartData\", \"target\": \"@\", \"tableRef\": \"" + table + "\", \"removeExtraSeries\": true }");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        Assert.AreEqual(9d, ChartOps.ChartOf(deck).Series.Single().Values[1].Number);
    }

    [TestMethod]
    public void SetChartData_RefusesAnUnreadableSource()
    {
        _ = ChartOps.Refused("""{ "op": "setChartData", "target": "@", "csv": "q,North\nQ1,many" }""", "PSA1605", "/csv");
        _ = ChartOps.Refused("""{ "op": "setChartData", "target": "@", "json": { "value": [], "pointer": "/no" } }""", "PSA1605", "/json/pointer");
        _ = ChartOps.Refused("""{ "op": "setChartData", "target": "@", "tableRef": "@" }""", "PSA1618", "/tableRef");
        _ = ChartOps.Refused("""{ "op": "setChartData", "target": "@", "csv": "q,a\nx,1", "series": [] }""", "PSA1602", "");
    }

    [TestMethod]
    public void SetDataLabels_ShowsTheTextsOfCells()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());

        ApplyResult result = ChartOps.Apply(
            deck,
            """
            { "op": "setWorkbookCells", "target": "@", "anchor": "Sheet1!D2", "values": [ [ "low" ], [ "high" ] ] },
            { "op": "setDataLabels", "target": "@/series:0", "valueFromCellsRange": "Sheet1!$D$2:$D$3" }
            """);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        using Presentation again = ChartOps.Load(Formats.Pptx.Charts.ChartDeck.Save(deck));
        DataLabelSettings labels = ChartOps.ChartOf(again).Series[0].DataLabels!;
        Assert.AreEqual("Sheet1!$D$2:$D$3", labels.ValueFromCellsRange!.Formula);
        Assert.AreEqual("high", labels.ValueFromCellsRange[1].Text);
        Assert.IsTrue(labels.ShowValueFromCells);
    }

    [TestMethod]
    public void SetWorkbookCells_WithoutRecalculation_KeepsTheValuesOfFormulas()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        _ = ChartOps.Apply(deck, """{ "op": "setWorkbookCells", "target": "@", "anchor": "Sheet1!B3", "values": [ [ { "formula": "B2*10" } ] ] }""");
        Assert.AreEqual(10d, ChartOps.ChartOf(deck).Series[0].Values[1].Number);

        _ = ChartOps.Apply(deck, """{ "op": "setWorkbookCells", "target": "@", "anchor": "Sheet1!B2", "values": [ [ 7 ] ], "recalculate": false }""");
        Assert.AreEqual(10d, ChartOps.ChartOf(deck).Series[0].Values[1].Number);

        ApplyResult result = ChartOps.Apply(deck, """{ "op": "refreshChartData", "target": "@", "mode": "full" }""");
        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        Assert.AreEqual(70d, ChartOps.ChartOf(deck).Series[0].Values[1].Number);
    }

    [TestMethod]
    public void SetChartExOptions_ChangesTheSettingsOfTheSeries()
    {
        const string Operation = """{ "op": "setChartExOptions", "target": "@", "subtotals": [1], "showConnectorLines": false }""";
        byte[] package = Waterfall();

        ChartOps.Same(
            Operation,
            static chart =>
            {
                var settings = (WaterfallSettings)chart.Series[0].Extended!;
                settings.SetSubtotal(1, true);
                settings.ShowConnectorLines = false;
            },
            deckBytes: package);

        using Presentation deck = ChartOps.Load(package);
        _ = ChartOps.Apply(deck, Operation);
        using Presentation again = ChartOps.Load(Formats.Pptx.Charts.ChartDeck.Save(deck));
        var saved = (WaterfallSettings)ChartOps.ChartOf(again).Series[0].Extended!;
        Assert.AreEqual(1, saved.Subtotals.Single());
        Assert.IsFalse(saved.ShowConnectorLines);
    }

    [TestMethod]
    public void SetChartExOptions_RefusesWhatTheLayoutDoesNotHave()
    {
        byte[] package = Waterfall();

        _ = ChartOps.Refused("""{ "op": "setChartExOptions", "target": "@", "showConnectorLines": true }""", "PSA1606", "/target");
        _ = ChartOps.Refused("""{ "op": "setChartExOptions", "target": "@", "parentLabelLayout": "banner" }""", "PSA1606", "/parentLabelLayout", deckBytes: package);
        _ = ChartOps.Refused("""{ "op": "setChartExOptions", "target": "@", "subtotals": [9] }""", "PSA1604", "/subtotals", deckBytes: package);
    }

    /// <summary>A deck with a waterfall chart of three points, made with the model: the data of an extended chart cannot be edited yet.</summary>
    private static byte[] Waterfall()
    {
        using var deck = Presentation.Create();
        var frame = new ChartFrame("http://schemas.microsoft.com/office/drawing/2014/chartex", new Chart(ChartKind.Extended));
        deck.Slides.Add(deck.Masters[0].Layouts.Single(static layout => layout.Name == "Blank")).Shapes.Shapes.Add(frame);
        _ = frame.Chart.AddAxis(0, AxisKind.Category, 1);
        _ = frame.Chart.AddGroup(new ExtendedChartGroup(ExtendedChartLayout.Waterfall), 0).AddSeries(0, points: 3);
        frame.Chart.MarkLoaded();
        return Formats.Pptx.Charts.ChartDeck.Save(deck);
    }

    [TestMethod]
    public void DeckView_SaysThatAWorkbookWasRecovered()
    {
        // A chart part with caches and no workbook.
        const string Series = "<c:barChart><c:barDir val=\"col\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>"
            + "<c:val><c:numRef><c:f>Data!$B$2</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>5</c:v></c:pt></c:numCache></c:numRef></c:val></c:ser>";
        Chart chart = new Formats.Pptx.Charts.ChartDeck { PlotArea = "<c:layout/>" + Series + Formats.Pptx.Charts.ChartDeck.AxisIds + "</c:barChart>" + Formats.Pptx.Charts.ChartDeck.Axes }.LoadChart();
        _ = chart.Data.GetWorkbook();

        JsonElement view = ChartViewJson.Of(chart, DetailLevel.Full);

        Assert.AreEqual(chart.Data.IsWorkbookRecovered, view.GetProperty("workbook").TryGetProperty("recovered", out _));
        Assert.IsTrue(chart.Data.IsWorkbookRecovered, "The fixture must have a recovered workbook.");
    }
}
