// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Rendering.Tests.Agent.View;

/// <summary><c>docs/agents/charts-rendering.md</c> names every field, rule, threshold, factor and decision that the code has (T17.30.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-175")]
[Requirement("FR-AIX-092")]
public sealed class ChartRenderingDocsTests
{
    private static readonly string s_document = File.ReadAllText(Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "docs", "agents", "charts-rendering.md")).ReplaceLineEndings("\n");

    [TestMethod]
    public void EveryRule_IsListedWithItsThresholds()
    {
        ILintRule[] rules = [.. new RenderingLintModule().Rules.Where(static rule => rule.Descriptor.Id.StartsWith("PSL17", StringComparison.Ordinal))];

        Assert.HasCount(13, rules);
        foreach (ILintRule rule in rules)
        {
            string row = Row(rule.Descriptor.Id);
            foreach (LintThreshold threshold in rule.Descriptor.Thresholds)
            {
                Assert.Contains("`" + threshold.Name + "` " + threshold.DefaultValue.ToString(CultureInfo.InvariantCulture), row);
            }
        }
    }

    [TestMethod]
    public void EveryDecisionFactorAndError_IsListed()
    {
        foreach (ChartDecisionKind kind in Enum.GetValues<ChartDecisionKind>())
        {
            string name = kind.ToString();
            _ = Row(char.ToLowerInvariant(name[0]) + name[1..]);
        }

        using var deck = new ChartTestDeck();
        foreach (ReadabilityFactor factor in ChartReadability.Evaluate(deck.GetLayout(deck.AddColumns())).Factors)
        {
            _ = Row(factor.Name);
        }

        _ = Row("PSA1701");
        _ = Row("PSA1702");
    }

    [TestMethod]
    public void EveryRenderOption_IsListed()
    {
        foreach (PropertyInfo option in typeof(ChartRenderOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static option => option.Name != nameof(ChartRenderOptions.Accessibility)))
        {
            _ = Row(option.Name);
        }

        foreach (PropertyInfo option in typeof(ChartAccessibilityOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            _ = Row("Accessibility." + option.Name);
        }
    }

    [TestMethod]
    [DataRow(ChartType.ClusteredColumn)]
    [DataRow(ChartType.Pie)]
    [DataRow(ChartType.Histogram)]
    [DataRow(ChartType.BoxAndWhisker)]
    [DataRow(ChartType.Waterfall)]
    public void EveryFieldOfTheLayout_IsNamed(ChartType type)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.Presentation.Slides[0].Shapes.Shapes.AddChart(type, new(Primitives.Length.FromPoints(20), Primitives.Length.FromPoints(20), Primitives.Length.FromPoints(400), Primitives.Length.FromPoints(250))).Chart;
        _ = chart.ShowLegend(LegendPosition.Right);
        _ = chart.SetTitle("A title");
        if (type == ChartType.ClusteredColumn)
        {
            chart.Series[0].AddTrendline(TrendlineType.Linear).DisplayEquation = true;
        }

        var missing = new SortedSet<string>(StringComparer.Ordinal);
        JsonElement layout = ChartViewDeck.Describe(deck, DetailLevel.Full).GetProperty("layout");
        missing.UnionWith(Fields(layout).Where(static field => !s_document.Contains("`" + field + "`", StringComparison.Ordinal)));

        Assert.IsEmpty(missing, string.Join(' ', missing));
    }

    // The numbers of a decision have names of their own for each reason.
    private static IEnumerable<string> Fields(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Array => element.EnumerateArray().SelectMany(Fields),
            JsonValueKind.Object => element.EnumerateObject().SelectMany(static member => member.Name == "measured" ? [member.Name] : Fields(member.Value).Prepend(member.Name)),
            _ => [],
        };
    }

    private static string Row(string name)
    {
        return s_document.Split('\n').SingleOrDefault(line => line.StartsWith("| `" + name + "` |", StringComparison.Ordinal)) ?? throw new AssertFailedException(name + " has no row.");
    }
}
