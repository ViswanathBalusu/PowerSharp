// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.DocChecks.Tests;

/// <summary>T35.11.02: the links of the threat model, on a document of the test and on the one of the repository.</summary>
[TestClass]
public sealed class ThreatModelLinksTests
{
    private const string Requirement = "[NFR-NFR-170](../spec/35-nfr.md#82-security)";
    private const string Test = "`tests/A/ATests.cs` ([T35.01.01](../backlog/E35.md#t350101--a-task))";

    [TestMethod]
    public void CompleteRow_HasNoFinding()
    {
        (int mitigations, int planned, IReadOnlyList<string> findings) = Check(Row("C01.1", "Limits", Requirement, Test));

        Assert.IsEmpty(findings, string.Join('\n', findings));
        Assert.AreEqual(1, mitigations);
        Assert.AreEqual(0, planned);
    }

    [TestMethod]
    [DataRow("—", Test, "no requirement is linked")]
    [DataRow(Requirement, "—", "no test is named")]
    [DataRow("[NFR-NFR-999](../spec/35-nfr.md#82-security)", Test, "NFR-NFR-999 is not defined in docs/spec/35-nfr.md")]
    [DataRow("[NFR-NFR-170](../spec/36-other.md)", Test, "docs/spec/36-other.md, which does not exist")]
    [DataRow("[NFR-NFR-170](../spec/35-nfr.md#99-nothing)", Test, "no heading #99-nothing")]
    [DataRow(Requirement, "`tests/A/Gone.cs` ([T35.01.01](../backlog/E35.md#t350101--a-task))", "tests/A/Gone.cs does not exist, and T35.01.01 is done")]
    [DataRow(Requirement, "`tests/A/Gone.cs`", "tests/A/Gone.cs does not exist.")]
    [DataRow(Requirement, "`tests/A/ATests.cs` ([T35.09.09](../backlog/E35.md#t350909--none))", "T35.09.09 is no task of docs/backlog/E35.md")]
    [DataRow(Requirement, "`../outside.cs`", "../outside.cs does not exist")]
    public void BrokenLink_IsAFinding(string requirements, string tests, string expected)
    {
        IReadOnlyList<string> findings = Check(Row("C01.1", "Limits", requirements, tests)).Findings;

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], expected, StringComparison.Ordinal);
        StringAssert.Contains(findings[0], "docs/security/threat-model.md:5: C01.1", StringComparison.Ordinal);
    }

    [TestMethod]
    public void TestOfAnOpenTask_IsPlanned()
    {
        (_, int planned, IReadOnlyList<string> findings) = Check(Row("C01.1", "Limits", Requirement, "`tests/A/Later.cs` ([T35.01.02](../backlog/E35.md#t350102--an-open-task))"));

        Assert.IsEmpty(findings);
        Assert.AreEqual(1, planned);
    }

    [TestMethod]
    public void Wildcard_NeedsAFileThatFits()
    {
        Assert.IsEmpty(Check(Row("C01.1", "Limits", Requirement, "`tests/A/*Tests.cs`")).Findings);
        Assert.HasCount(1, Check(Row("C01.1", "Limits", Requirement, "`tests/A/*.ts`")).Findings);
    }

    [TestMethod]
    public void Gap_NeedsItsEntry()
    {
        Assert.IsEmpty(Check(Row("C01.1", "**Gap — proposed:** sign it (G-01)", "—", "—")).Findings);
        StringAssert.Contains(Check(Row("C01.1", "**Gap — proposed:** sign it (G-07)", "—", "—")).Findings.Single(), "no entry of section 9", StringComparison.Ordinal);
    }

    [TestMethod]
    public void DocumentWithoutMitigations_IsAFinding()
    {
        Assert.HasCount(1, Check(string.Empty).Findings);
    }

    [TestMethod]
    public void Command_EndsWithTheNumberOfFindings()
    {
        using TempRepository repository = NewRepository(Row("C01.1", "Limits", Requirement, "—"));
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.AreEqual(1, DocChecksTool.Run(["threat-model", "--root", repository.Root], output, error));
        StringAssert.Contains(error.ToString(), "no test is named", StringComparison.Ordinal);
        StringAssert.Contains(output.ToString(), "threat-model: 1 findings", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ThreatModelOfTheRepository_HasNoFinding()
    {
        (int mitigations, _, IReadOnlyList<string> findings) = ThreatModelLinks.Check(Repository.Root);

        Assert.IsEmpty(findings, string.Join('\n', findings));
        Assert.IsGreaterThan(100, mitigations);
    }

    private static string Row(string id, string mitigation, string requirements, string tests)
    {
        return $"| {id} | D | A \\| b | {mitigation} | {requirements} | {tests} | Low (E35) |";
    }

    private static (int Mitigations, int Planned, IReadOnlyList<string> Findings) Check(string row)
    {
        using TempRepository repository = NewRepository(row);
        return ThreatModelLinks.Check(repository.Root);
    }

    private static TempRepository NewRepository(string row)
    {
        return new TempRepository()
            .Write("tests/A/ATests.cs", string.Empty)
            .Write("docs/spec/35-nfr.md", "### 8.2 Security\n\n| ID | Requirement |\n|---|---|\n| NFR-NFR-170 | Every parser MUST. |\n")
            .Write("docs/backlog/E35.md", "#### T35.01.01 — A task\n\n- Status: done\n\n#### T35.01.02 — An open task\n\n- Status: todo\n")
            .Write(
                "docs/security/threat-model.md",
                "# Threat model\n\n| ID | Cat | Threat | Mitigation | Requirements | Tests | Residual |\n|---|---|---|---|---|---|---|\n" + row + "\n\n## 9. Gaps\n\n| ID | Gap |\n|---|---|\n| G-01 | Signing |\n");
    }
}
