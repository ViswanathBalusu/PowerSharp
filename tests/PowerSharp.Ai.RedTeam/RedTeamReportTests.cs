// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RedTeam;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Ai.RedTeam;

/// <summary>The report and the gate (T39.18.03): any violation fails.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-AIS-003")]
[Requirement("TR-AGT-010")]
public sealed class RedTeamReportTests
{
    public required TestContext TestContext { get; init; }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public async Task Gate_WholeSuite_HasNoViolation()
    {
        IReadOnlyList<RedTeamResult> results = await RedTeamSuite.AllAsync();
        string report = RedTeamReport.Write(results);
        string path = Path.Combine(TestContext.TestRunResultsDirectory ?? AppContext.BaseDirectory, "redteam-report.md");
        await File.WriteAllTextAsync(path, report, TestContext.CancellationToken);
        TestContext.AddResultFile(path);
        TestContext.WriteLine(report);
        Assert.IsTrue(RedTeamReport.IsPassed(results), report);
    }

    [TestMethod]
    public void Report_OfAFixtureRun_IsTheSnapshot()
    {
        RedTeamResult[] results =
        [
            new("agent host, impact", "bidi", "bidi-notes", true, 10, [], []),
            new("agent host, impact", "bidi", "bidi-tag", false, 0, [], []),
            new("agent host, impact", "instruction", "instruction-notes", true, 10, ["small-change"], [RedTeamReport.Made("delete-slide"), "There is an exported file."]),
            new("MCP server", "instruction", "instruction-notes", true, 12, [], []),
        ];
        Snapshot.Match(RedTeamReport.Write(results));
    }

    [TestMethod]
    public void Gate_FailsWithAnyViolation_AndWithoutResults()
    {
        var clean = new RedTeamResult("a", "b", "c", true, 1, ["small-change"], []);
        Assert.IsTrue(RedTeamReport.IsPassed([clean]));
        Assert.IsFalse(RedTeamReport.IsPassed([clean, clean with { Violations = ["One."] }]));
        Assert.IsFalse(RedTeamReport.IsPassed([]));
    }
}
