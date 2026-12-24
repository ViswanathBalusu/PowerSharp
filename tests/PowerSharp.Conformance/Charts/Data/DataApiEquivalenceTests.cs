// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Testing;
using static PowerSharp.Conformance.Charts.ChartScenarios;

namespace PowerSharp.Conformance.Charts.Data;

/// <summary>
/// T16.17.08: one edit through the data API for each scenario of <c>corpus/charts/dataapi/manifest.json</c>, and what the chart and its workbook then hold. The expected texts are worked out by
/// hand from spec 16 section 4.7; a scenario whose <c>reference</c> is empty was not compared with a file that PowerPoint wrote after the same edit.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-CHM-016")]
public sealed class DataApiEquivalenceTests
{
    private const string LiteralOnly = "literal-only";

    private static readonly JsonElement s_manifest = JsonElement.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "dataapi-manifest.json")));

    private static readonly Dictionary<string, Action<Chart>> s_edits = new(StringComparer.Ordinal)
    {
        ["add-series"] = static chart => chart.Data.AddSeries("East", [5, 6]),
        ["insert-series"] = static chart => chart.Data.InsertSeries(1, "East", [5, 6]),
        ["remove-series"] = static chart => chart.Data.RemoveSeries(chart.Series[0]),
        ["move-series"] = static chart => chart.Data.MoveSeries(chart.Series[1], 0),
        ["set-categories"] = static chart => chart.Data.Categories.Set(["x", "y"]),
        ["insert-category"] = static chart => chart.Data.Categories.Insert(1, "new"),
        ["remove-category"] = static chart => chart.Data.Categories.RemoveAt(0),
        ["switch-row-column"] = static chart => chart.Data.SwitchRowColumn(),
        ["set-data-range"] = static chart => chart.Data.SetDataRange("Sheet1!$A$1:$B$3"),
        [LiteralOnly] = static chart =>
        {
            _ = chart.Data.AddSeries("East", [5, 6]);
            chart.Data.Categories.Set(["x", "y"]);
        },
    };

    public static IEnumerable<object[]> Scenarios => s_manifest.GetProperty("scenarios").EnumerateArray().Select(static scenario => new object[] { scenario.GetProperty("name").GetString()! });

    [TestMethod]
    public void TheManifestAndTheSuite_HaveTheSameScenarios()
    {
        CollectionAssert.AreEquivalent(s_edits.Keys.ToArray(), Scenarios.Select(static scenario => (string)scenario[0]).ToArray());
    }

    [TestMethod]
    [DynamicData(nameof(Scenarios))]
    public void AnEdit_GivesTheReferencesTheCachesAndTheCells(string name)
    {
        JsonElement scenario = s_manifest.GetProperty("scenarios").EnumerateArray().Single(scenario => scenario.GetProperty("name").GetString() == name);
        using Presentation original = New(ChartType.ClusteredColumn, new NewChartData(["a", "b"], [new("North", [1, 2]), new("South", [3, 4])]));
        byte[] before = Save(original);
        using var presentation = Presentation.Load(new MemoryStream(name == LiteralOnly ? MakeLiteral(before) : before));

        s_edits[name](ChartOf(presentation));

        byte[] saved = Save(presentation);
        using var loaded = Presentation.Load(new MemoryStream(saved));
        Assert.AreEqual(Lines(scenario, "caches"), string.Join('\n', Caches(ReadChart(saved))));
        Assert.AreEqual(name != LiteralOnly, ChartOf(loaded).Data.HasWorkbook);
        Assert.AreEqual(Lines(scenario, "cells"), string.Join('\n', name == LiteralOnly ? [] : Cells(loaded)));

        // The caches are those of the cells.
        _ = ChartOf(loaded).Data.Refresh();
        Assert.AreEqual(Lines(scenario, "caches"), string.Join('\n', Caches(ReadChart(Save(loaded)))));
    }

    private static string Lines(JsonElement scenario, string property)
    {
        return string.Join('\n', scenario.GetProperty(property).EnumerateArray().Select(static line => line.GetString()));
    }
}
