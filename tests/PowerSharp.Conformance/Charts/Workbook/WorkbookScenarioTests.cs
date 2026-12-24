// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using static PowerSharp.Conformance.Charts.ChartScenarios;

namespace PowerSharp.Conformance.Charts.Workbook;

/// <summary>
/// T16.03.01: edits of chart data from end to end through the public API: change cells or data, recalculate, refresh, save and load again. The caches that must come out are in
/// <c>corpus/charts/workbooks/scenarios/manifest.json</c>, worked out by hand from the rules that <c>corpus/charts/refresh</c> measured; the files of PowerPoint for the same edits are not recorded yet.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-CHM-015")]
[Requirement("FR-CHM-340")]
[Requirement("FR-CHM-341")]
[Requirement("FR-CHM-342")]
public sealed class WorkbookScenarioTests
{
    private static readonly JsonElement s_manifest = JsonElement.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "workbook-scenarios-manifest.json")));

    private static readonly Dictionary<string, Func<Presentation>> s_scenarios = new(StringComparer.Ordinal)
    {
        ["cells-and-formulas"] = CellsAndFormulas,
        ["series-and-categories"] = SeriesAndCategories,
        ["hidden-rows"] = HiddenRows,
        ["blanks-and-errors"] = BlanksAndErrors,
        ["multi-level-categories"] = MultiLevelCategories,
        ["waterfall-cells"] = WaterfallCells,
        ["treemap-sizes"] = TreemapSizes,
        ["dates-1900"] = static () => Dates(isDate1904: false),
        ["dates-1904"] = static () => Dates(isDate1904: true),
        ["unsupported-function"] = UnsupportedFunction,
    };

    public static IEnumerable<object[]> Scenarios => s_manifest.GetProperty("scenarios").EnumerateArray().Select(static scenario => new object[] { scenario.GetProperty("name").GetString()! });

    [TestMethod]
    public void TheManifestAndTheSuite_HaveTheSameScenarios()
    {
        CollectionAssert.AreEquivalent(s_scenarios.Keys.ToArray(), Scenarios.Select(static scenario => (string)scenario[0]).ToArray());
    }

    [TestMethod]
    [DynamicData(nameof(Scenarios))]
    public void EditRecalculateRefreshAndSave(string name)
    {
        JsonElement scenario = s_manifest.GetProperty("scenarios").EnumerateArray().Single(scenario => scenario.GetProperty("name").GetString() == name);
        using Presentation presentation = s_scenarios[name]();
        Chart chart = ChartOf(presentation);

        _ = chart.Data.Refresh();

        Assert.IsFalse(chart.Series.Any(static series => series.Values.IsCacheStale || series.Categories.IsCacheStale));
        byte[] saved = Save(presentation);
        string[] expected = [.. scenario.GetProperty("caches").EnumerateArray().Select(static line => line.GetString()!)];
        Assert.AreEqual(string.Join('\n', expected), string.Join('\n', Caches(ReadChart(saved))));
        Snapshot.Match(ReadChart(saved).ToString(), name + ".chart", ".xml");
        Snapshot.Match(ReadSheet(saved).ToString(), name + ".sheet", ".xml");

        // What was saved needs no refresh: the cells of the file give the same caches.
        using var loaded = Presentation.Load(new MemoryStream(saved));
        _ = ChartOf(loaded).Data.Refresh();
        Assert.AreEqual(string.Join('\n', expected), string.Join('\n', Caches(ReadChart(Save(loaded)))));
    }

    // Without a call of Refresh a save does the same.
    [TestMethod]
    public void ASave_RefreshesStaleCaches()
    {
        using Presentation presentation = CellsAndFormulas();
        Assert.IsTrue(ChartOf(presentation).Series[0].Values.IsCacheStale);

        string[] caches = [.. Caches(ReadChart(Save(presentation)))];

        CollectionAssert.AreEqual(s_manifest.GetProperty("scenarios")[0].GetProperty("caches").EnumerateArray().Select(static line => line.GetString()).ToArray(), caches);
    }

    private static Presentation CellsAndFormulas()
    {
        Presentation presentation = New(ChartType.ClusteredColumn, new NewChartData(["a", "b", "c"], [new("Price", [1, 2, 3]), new("Double", [0, 0, 0])]));
        ChartWorkbook workbook = ChartOf(presentation).Data.GetWorkbook();
        Cell(workbook, "C2").SetFormula("=B2*2");
        Cell(workbook, "C3").SetFormula("=C2+B3");
        Cell(workbook, "C4").SetFormula("=SUM(B2:B4)");
        _ = workbook.Recalculate();
        Cell(workbook, "B2").SetValue(10.5);
        Cell(workbook, "A4").SetValue("last");
        return presentation;
    }

    private static Presentation SeriesAndCategories()
    {
        Presentation presentation = New(ChartType.Line, new NewChartData(["a", "b"], [new("North", [1, 2]), new("South", [3, 4])]));
        Chart chart = ChartOf(presentation);
        chart.Series[0].SetName("Up");
        chart.Series[0].SetValues([5, null, 7]);
        chart.Series[1].SetValues([1, 2, 3]);
        chart.Data.Categories.Set(["x", "y", "z"]);
        _ = chart.Data.AddSeries("New", [0.1, 0.2, 0.3]);
        chart.Data.Categories.RemoveAt(0);
        return presentation;
    }

    private static Presentation HiddenRows()
    {
        using Presentation original = New(ChartType.ClusteredBar, new NewChartData(["a", "b", "c", "d"], [new("S", [1, 2, 3, 4])]));
        var presentation = Presentation.Load(new MemoryStream(EditSheet(Save(original), static sheet => Row(sheet, 3).SetAttributeValue("hidden", "1"))));
        Cell(ChartOf(presentation).Data.GetWorkbook(), "B4").SetValue(30d);
        return presentation;
    }

    private static Presentation BlanksAndErrors()
    {
        Presentation presentation = New(ChartType.ClusteredColumn, new NewChartData(["a", "b", "c", "d", "e"], [new("S", [1, 2, 3, 4, 5])]));
        ChartWorkbook workbook = ChartOf(presentation).Data.GetWorkbook();
        Cell(workbook, "B2").SetValue((string?)null);
        Cell(workbook, "B3").SetFormula("=NA()");
        Cell(workbook, "B4").SetFormula("=1/0");
        Cell(workbook, "B5").SetValue("text");
        Cell(workbook, "B6").SetValue(true);
        Cell(workbook, "A3").SetValue((string?)null);
        return presentation;
    }

    private static Presentation MultiLevelCategories()
    {
        Presentation presentation = New(ChartType.ClusteredColumn, new NewChartData([new("S", [1, 2, 3])]) { Levels = [["H1", "H2", "H1"], ["2024", null, "2025"]] });
        ChartWorkbook workbook = ChartOf(presentation).Data.GetWorkbook();
        Cell(workbook, "A4").SetValue("later");
        Cell(workbook, "B3").SetValue("rest");
        return presentation;
    }

    private static Presentation WaterfallCells()
    {
        Presentation presentation = New(ChartType.Waterfall, new NewChartData(["start", "more", "less"], [new("Flow", [10, 5, -3])]));
        ChartWorkbook workbook = ChartOf(presentation).Data.GetWorkbook();
        Cell(workbook, "B3").SetFormula("=B2/4");
        Cell(workbook, "A4").SetValue("end");
        return presentation;
    }

    private static Presentation TreemapSizes()
    {
        Presentation presentation = New(ChartType.Treemap, new NewChartData([new("Area", [1, 2, 3])]) { Levels = [["Apple", "Pear", "Almond"], ["Fruit", null, "Nuts"]] });
        Chart chart = ChartOf(presentation);
        chart.Series[0].SetSizes([4, 5, 6]);
        Cell(chart.Data.GetWorkbook(), "C4").SetValue(7.25);
        return presentation;
    }

    private static Presentation Dates(bool isDate1904)
    {
        Presentation presentation = New(ChartType.Line, new NewChartData(["a", "b"], [new("S", [1, 2])]));
        Chart chart = ChartOf(presentation);
        chart.Date1904 = isDate1904;
        chart.Data.Categories.SetDates([new DateOnly(2024, 1, 31), new DateOnly(2024, 2, 29)], "yyyy-mm-dd");
        Cell(chart.Data.GetWorkbook(), "A2").SetValue(new DateTime(2024, 1, 15, 0, 0, 0, DateTimeKind.Unspecified));
        return presentation;
    }

    private static Presentation UnsupportedFunction()
    {
        using Presentation original = New(ChartType.ClusteredColumn, new NewChartData(["a", "b"], [new("S", [1, 2])]));
        var presentation = Presentation.Load(new MemoryStream(EditSheet(Save(original), static sheet =>
        {
            XElement cell = Row(sheet, 3).Elements().Single(static cell => (string?)cell.Attribute("r") == "B3");
            cell.AddFirst(new XElement(cell.Name.Namespace + "f", "CUBEVALUE(\"a\",\"b\")"));
        })));
        ChartWorkbook workbook = ChartOf(presentation).Data.GetWorkbook();
        Cell(workbook, "B2").SetValue(8d);
        Assert.AreEqual("CUBEVALUE", string.Join(' ', workbook.Recalculate(new RecalculationOptions { Full = true }).UnsupportedFunctions));
        return presentation;
    }
}
