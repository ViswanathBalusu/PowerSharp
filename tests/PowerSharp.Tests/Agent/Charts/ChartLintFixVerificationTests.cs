// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;

namespace PowerSharp.Tests.Agent.Charts;

/// <summary>Applying the suggested operations of a finding removes it (spec 16 section 12.5).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-435")]
public sealed class ChartLintFixVerificationTests
{
    [TestMethod]
    [DataRow("PSL1601")]
    [DataRow("PSL1602")]
    [DataRow("PSL1603")]
    [DataRow("PSL1604")]
    [DataRow("PSL1605")]
    [DataRow("PSL1606")]
    [DataRow("PSL1607")]
    [DataRow("PSL1608")]
    [DataRow("PSL1609")]
    [DataRow("PSL1610")]
    [DataRow("PSL1611")]
    [DataRow("PSL1613")]
    public void SuggestedOperations_RemoveTheFinding(string code)
    {
        (Chart chart, _) = ChartLintCases.Break(code);
        Presentation deck = chart.Presentation!;
        LintFinding finding = ChartLintCases.Findings(deck, code)[0];
        Assert.IsNotEmpty(finding.SuggestedOps);

        ApplyResult result = ChartOps.Engine.Apply(deck, [.. finding.SuggestedOps], ApplyOptions.Default);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        Assert.IsEmpty(ChartLintCases.Findings(deck, code));
    }
}
