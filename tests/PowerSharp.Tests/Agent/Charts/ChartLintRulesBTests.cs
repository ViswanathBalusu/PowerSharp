// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;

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
}
