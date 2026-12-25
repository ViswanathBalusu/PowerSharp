// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
public sealed class ChartSummaryAgentTests
{
    private static string View(Presentation deck, DescribeOptions options)
    {
        return deck.Describe(options).ToJson();
    }

    [TestMethod]
    public void TheViewHoldsTheSummaryAtFull()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package(prepare: static chart => chart.RemoveTitle()));
        string full = View(deck, new DescribeOptions(DetailLevel.Full));
        StringAssert.Contains(full, "\"altText\":\"Clustered column chart of North and South");
        Assert.DoesNotContain("\"header\"", full);
        StringAssert.Contains(View(deck, new DescribeOptions(DetailLevel.Full) { ChartDataTables = true }), "\"header\":[\"\",\"a\",\"b\"]");
        Assert.DoesNotContain("\"altText\":\"Clustered", View(deck, new DescribeOptions(DetailLevel.Content)));
    }

    [TestMethod]
    public void TheOperationWritesTheTextWhereThereIsNone()
    {
        const string Operation = """{ "op": "applyChartSummary", "target": "@", "includeTitle": true }""";
        ChartOps.Same(Operation, static chart =>
        {
            ChartSummary summary = chart.CreateSummary();
            chart.Frame.AltText = summary.AltText;
            chart.Frame.AltTextTitle = summary.Title ?? summary.TypePhrase;
        });
    }

    [TestMethod]
    public void ATextThatIsThereStaysUnlessOverwriteIsAsked()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package(prepare: static chart => chart.Frame.AltText = "Mine"));
        _ = ChartOps.Apply(deck, """{ "op": "applyChartSummary", "target": "@" }""");
        Assert.AreEqual("Mine", ChartOps.ChartOf(deck).Frame.AltText);
        _ = ChartOps.Apply(deck, """{ "op": "applyChartSummary", "target": "@", "overwrite": true }""");
        Assert.AreEqual(ChartOps.ChartOf(deck).CreateSummary().AltText, ChartOps.ChartOf(deck).Frame.AltText);
    }

    [TestMethod]
    public void TheSuggestedOperationClearsTheFinding()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        LintFinding finding = ChartOps.Lint(deck, "PSL3810").Single();
        ApplyResult result = ChartOps.Engine.Apply(deck, finding.SuggestedOps, ApplyOptions.Default);
        Assert.IsEmpty(result.Errors, ChartOps.Errors(result));
        Assert.IsEmpty(ChartOps.Lint(deck, "PSL3810"));
    }
}
