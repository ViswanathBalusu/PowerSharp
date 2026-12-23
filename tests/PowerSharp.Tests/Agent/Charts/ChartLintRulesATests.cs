// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Agent.Charts;

/// <summary>Charts that break one of the rules, and the same rule on a chart that does not.</summary>
internal static class ChartLintCases
{
    public static (Chart Chart, ChartType Type) Break(string code)
    {
        ChartType type = code switch
        {
            "PSL1601" or "PSL1602" => ChartType.Pie,
            "PSL1603" => ChartType.ClusteredColumn3D,
            "PSL1613" => ChartType.StackedColumn,
            _ => ChartType.ClusteredColumn,
        };
        Chart chart = DataCharts.Small(type);
        switch (code)
        {
            case "PSL1601" or "PSL1613":
                chart.Series[0].SetValues([-1, 2]);
                break;
            case "PSL1602":
                chart.Data.Categories.Set(["a", "b", "c", "d", "e", "f", "g", "h"]);
                chart.Series[0].SetValues([1, 1, 1, 1, 1, 1, 1, 1]);
                break;
            case "PSL1604":
                chart.Series[0].Values.MarkCacheStale();
                break;
            case "PSL1605":
                chart.Data.Load(ChartDataSourceKind.ExternalWorkbook, null, new Uri("file:///data.xlsx"), autoUpdate: false);
                break;
            case "PSL1606":
                ChartAxis values = chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
                values.Scaling = values.Scaling with { Minimum = 1 };
                break;
            case "PSL1607":
                chart.Series[1].SetType(ChartType.Line, AxisGroup.Secondary);
                break;
            case "PSL1608":
                chart.Data.RemoveSeries(chart.Series[1], clearCells: true);
                _ = chart.ShowLegend();
                break;
            case "PSL1610":
                chart.Series[1].SetValues([null, null]);
                break;
            case "PSL1611":
                for (int i = 0; i < 7; i++)
                {
                    _ = chart.Data.AddSeries("S" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), [1, 2]);
                }

                break;
            case "PSL1612":
                chart.Data.GetWorkbook().GetCell("Sheet1!D2").SetFormula("1/0");
                ChartData.EditCells(chart, static workbook => workbook.GetCell("Sheet1!B2").SetFormula("1/0"));
                break;
            case "PSL1614":
                ChartData.EditCells(chart, static workbook => workbook.GetCell("Sheet1!D2").SetFormula("WEBSERVICE(\"a\")"));
                break;
            default:
                break;
        }

        return (chart, type);
    }

    public static LintFinding[] Findings(Presentation deck, string code)
    {
        return [.. ChartOps.Lint(deck, code)];
    }
}

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-435")]
public sealed class ChartLintRulesATests
{
    [TestMethod]
    [DataRow("PSL1601", DiagnosticSeverity.Warning)]
    [DataRow("PSL1602", DiagnosticSeverity.Info)]
    [DataRow("PSL1603", DiagnosticSeverity.Info)]
    [DataRow("PSL1604", DiagnosticSeverity.Warning)]
    [DataRow("PSL1605", DiagnosticSeverity.Warning)]
    [DataRow("PSL1606", DiagnosticSeverity.Info)]
    [DataRow("PSL1607", DiagnosticSeverity.Warning)]
    public void Rule_FindsItsChart(string code, DiagnosticSeverity severity)
    {
        (Chart chart, _) = ChartLintCases.Break(code);

        LintFinding[] findings = ChartLintCases.Findings(chart.Presentation!, code);

        Assert.HasCount(1, findings);
        Assert.AreEqual(severity, findings[0].Severity);
    }

    [TestMethod]
    public void PlainColumnChart_HasNoneOfTheFindings()
    {
        Chart chart = DataCharts.Small();
        _ = chart.SetTitle("Sales");

        LintReport report = new DeckLinter(LintRuleRegistry.Core).Lint(chart.Presentation!);

        Assert.IsFalse(report.Findings.Any(static finding => finding.RuleId.StartsWith("PSL16", StringComparison.Ordinal)), string.Join(", ", report.Findings.Select(static finding => finding.RuleId)));
    }

    [TestMethod]
    public void ManySlices_HasAThreshold()
    {
        (Chart chart, _) = ChartLintCases.Break("PSL1602");
        LintOptions options = LintOptions.Default.WithRule("PSL1602", new LintRuleSettings { Thresholds = new System.Collections.Generic.Dictionary<string, double> { ["maxSlices"] = 8 } });

        LintReport report = new DeckLinter(LintRuleRegistry.Core).Lint(chart.Presentation!, options);

        Assert.IsFalse(report.Findings.Any(static finding => finding.RuleId == "PSL1602"));
    }
}
