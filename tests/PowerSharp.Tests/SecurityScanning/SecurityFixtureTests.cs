// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Contracts;
using PowerSharp.SecurityScanning;
using PowerSharp.Testing;
using PowerSharp.Tests.SecurityScanning.Fixtures;

namespace PowerSharp.Tests.SecurityScanning;

/// <summary>The scan on files with every problem and on files that only look like one (T40.26.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ENH-010")]
public sealed class SecurityFixtureTests
{
    public static IEnumerable<object[]> Problems()
    {
        return SecurityDeckBuilder.Problems.SelectMany(static entry => Enumerable.Range(0, entry.Value.Length).Select(index => new object[] { entry.Key, index }));
    }

    public static IEnumerable<object[]> Harmless()
    {
        return SecurityDeckBuilder.Harmless.Keys.Select(static name => new object[] { name });
    }

    [TestMethod]
    [DynamicData(nameof(Problems))]
    public void AProblem_IsFound_WithoutItsPayload(string rule, int index)
    {
        using Presentation deck = SecurityDeckBuilder.Load(SecurityDeckBuilder.Problems[rule][index]());

        SecurityScanReport report = deck.ScanSecurity();

        Assert.AreEqual(rule, string.Join(' ', report.Findings.Select(static finding => finding.RuleId).Where(static id => id.StartsWith("PSL", StringComparison.Ordinal)).Distinct()));
        Assert.DoesNotContain(SecurityDeckBuilder.Payload, SecurityReportContract.ToJson(report));
    }

    [TestMethod]
    [DynamicData(nameof(Harmless))]
    public void ALookAlike_IsNotFlagged(string name)
    {
        using Presentation deck = SecurityDeckBuilder.Load(SecurityDeckBuilder.Harmless[name]());

        SecurityScanReport report = deck.ScanSecurity();

        Assert.IsEmpty(report.Findings.Where(static finding => finding.RuleId.StartsWith("PSL", StringComparison.Ordinal)), string.Join('\n', report.Findings));
    }
}
