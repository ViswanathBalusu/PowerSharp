// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-435")]
public sealed class ChartLintRulesBTests
{
    [TestMethod]
    [DataRow("PSL1608", DiagnosticSeverity.Info)]
    [DataRow("PSL1609", DiagnosticSeverity.Warning)]
    [DataRow("PSL1610", DiagnosticSeverity.Warning)]
    [DataRow("PSL1611", DiagnosticSeverity.Info)]
    [DataRow("PSL1612", DiagnosticSeverity.Error)]
    [DataRow("PSL1613", DiagnosticSeverity.Info)]
    [DataRow("PSL1614", DiagnosticSeverity.Warning)]
    public void Rule_FindsItsChart(string code, DiagnosticSeverity severity)
    {
        (Chart chart, _) = ChartLintCases.Break(code);

        LintFinding[] findings = ChartLintCases.Findings(chart.Presentation!, code);

        Assert.HasCount(1, findings);
        Assert.AreEqual(severity, findings[0].Severity);
    }

    [TestMethod]
    public void Lint_ReadsNoWorkbookForRulesThatNeedNone()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        var off = new LintRuleSettings { Enabled = false };

        // PSL1612 names the cells that hold errors and PSL1614 the functions of the formulas, so only these two need the workbook.
        _ = new DeckLinter(LintRuleRegistry.Core).Lint(deck, new LintOptions { Rules = new Dictionary<string, LintRuleSettings> { ["PSL1612"] = off, ["PSL1614"] = off } });

        Assert.IsFalse(ChartOps.ChartOf(deck).Data.IsWorkbookLoaded);
    }
}
