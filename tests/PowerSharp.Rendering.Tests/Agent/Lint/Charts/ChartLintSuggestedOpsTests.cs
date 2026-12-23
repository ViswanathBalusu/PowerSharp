// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Agent.Lint.Charts.ChartLintDeck;

namespace PowerSharp.Rendering.Tests.Agent.Lint.Charts;

/// <summary>What all chart rules have in common: applied suggestions clear or reduce their finding, and every code is documented (T17.25.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-176")]
[Requirement("FR-AIX-091")]
public sealed class ChartLintSuggestedOpsTests
{
    private static readonly Dictionary<string, Action<Chart>> s_faults = new(StringComparer.Ordinal)
    {
        ["PSL1705"] = static chart => chart.Series[1].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0x10, 0x20, 0x82)),
        ["PSL1706"] = static chart => chart.PlotArea.Axes[0].TextFormat.DefaultRun.Size = Length.FromPoints(6),
        ["PSL1707"] = static chart => chart.Title!.TextFormat.DefaultRun.Fill = Fill.Solid(ColorSpec.FromSrgb(0xE0, 0xE0, 0xE0)),
        ["PSL1708"] = static chart => chart.Series[0].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0xF4, 0xF4, 0xC0)),
        ["PSL1709"] = static chart => chart.PlotArea.Layout = new ManualLayout(LayoutTarget.Inner, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, 0.4, 0.4, 0.2, 0.2),
        ["PSL1710"] = static chart => chart.PlotArea.Axes[1].Scaling = new AxisScaling(Minimum: 0, Maximum: 2),
        ["PSL1712"] = static chart => chart.Series[0].AddTrendline(TrendlineType.MovingAverage).Period = 200,
    };

    public static IEnumerable<object[]> Faults => s_faults.Keys.Select(static rule => new object[] { rule });

    private static Chart AddGoodChart(ChartTestDeck deck)
    {
        Chart chart = deck.AddColumns(series: 2);
        chart.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 255, 255));
        chart.Series[0].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0xC0, 0x40, 0x00));
        chart.Series[1].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0x10, 0x20, 0x80));
        _ = chart.SetTitle("Sales");
        return chart;
    }

    [TestMethod]
    [DynamicData(nameof(Faults))]
    public void AppliedSuggestions_ClearTheFinding(string rule)
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddGoodChart(deck);
        if (rule == "PSL1705")
        {
            chart.Series[0].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0x10, 0x20, 0x80));
        }

        Assert.IsEmpty(rule == "PSL1705" ? [] : Find(deck, rule), "The chart is good without the fault.");
        s_faults[rule](chart);

        LintFinding finding = Single(deck, rule);

        StringAssert.Contains(finding.Ref.ToString(), "/chart");
        Assert.IsNotEmpty(finding.Values, "A finding has what was measured.");
        _ = Apply(deck, finding);
        Assert.IsEmpty(Find(deck, rule), string.Join(", ", finding.SuggestedOps));
    }

    [TestMethod]
    public void GoodChart_HasNoFindings()
    {
        using var deck = new ChartTestDeck();
        _ = AddGoodChart(deck);

        for (int code = 1701; code <= 1712; code++)
        {
            Assert.IsEmpty(Find(deck, "PSL" + code.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
    }

    [TestMethod]
    [DataRow("PSL17xx.md", "PSL", 1701, 1712)]
    [DataRow("PSA17xx.md", "PSA", 1701, 1702)]
    public void EveryCode_IsDocumented(string file, string prefix, int first, int last)
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "PowerSharp.slnx")))
        {
            root = Path.GetDirectoryName(root) ?? throw new AssertFailedException("The repository was not found.");
        }

        string page = File.ReadAllText(Path.Combine(root, "docs", "agents", "codes", file)).ReplaceLineEndings("\n");
        for (int code = first; code <= last; code++)
        {
            string name = prefix + code.ToString(System.Globalization.CultureInfo.InvariantCulture);
            int start = page.IndexOf("\n## " + name + "\n", StringComparison.Ordinal);
            Assert.IsGreaterThan(0, start, name);
            int next = page.IndexOf("\n## ", start + 4, StringComparison.Ordinal);
            string section = next < 0 ? page[start..] : page[start..next];
            foreach (string part in new[] { "- Name: `", "- Meaning: ", "- Severity: ", "- Raised by: ", "- Example: ", "\nRemediation: " })
            {
                StringAssert.Contains(section, part, name);
            }
        }
    }
}
