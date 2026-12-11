using System.Text.Json;
using PowerSharp.Coverage;
using PowerSharp.SpecTool;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Tools.Tests.RequirementCoverage;

/// <summary>
/// Tests of the requirement coverage report (T36.11.03, FR-TST-443, FR-TST-012) against a fixture spec
/// (Fixtures/RequirementCoverage) and a fixture assembly written with <see cref="FixtureAssembly"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RequirementCoverageTests
{
    private static string[] TestsOf(RequirementCoverageReport report, string id)
    {
        return [.. report.Entries.Single(e => e.Requirement.Id == id).Tests.Select(t => t.Name)];
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void Build_FixtureSpecAndAssembly_ListsTheTestsOfEachRequirement()
    {
        using RequirementFixture fixture = new();

        RequirementCoverageReport report = fixture.Build();

        Assert.AreEqual(7, report.Entries.Count);
        Assert.AreEqual("Fixture.Tests.AlphaTests+Inner.NestedTest|Fixture.Tests.AlphaTests.Test1|Fixture.Tests.AlphaTests.Test2", string.Join("|", TestsOf(report, "FR-AAA-001")));
        Assert.AreEqual("Fixture.Tests.AlphaTests.Test2|Fixture.Tests.BetaTests.Custom", string.Join("|", TestsOf(report, "FR-AAA-003")));
        Assert.AreEqual("Fixture.Tests.BetaTests.AnnotatedHelper", string.Join("|", TestsOf(report, "NFR-BBB-001")));
        Assert.AreEqual(0, TestsOf(report, "FR-AAA-002").Length);
        Assert.AreEqual(3, report.Covered);
        Assert.AreEqual(5, report.TestsWithRequirements);
        Assert.AreEqual(5, report.TestsScanned);
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void P0WithoutTests_FixtureSpec_ListsTheUntestedP0Requirements()
    {
        using RequirementFixture fixture = new();
        RequirementCoverageReport report = fixture.Build();

        Assert.AreEqual("FR-AAA-002|FR-BBB-002", string.Join("|", report.P0WithoutTests().Select(e => e.Requirement.Id)));
        Assert.AreEqual("FR-AAA-002", string.Join("|", report.P0WithoutTests(dueBy: 2).Select(e => e.Requirement.Id)));
        Assert.AreEqual(0, report.P0WithoutTests(dueBy: 1).Count);
    }

    [TestMethod]
    [Requirement("FR-TST-012")]
    public void Build_TestNamesUndefinedId_ReportsItAsUnknown()
    {
        using RequirementFixture fixture = new();

        RequirementCoverageReport report = fixture.Build();

        UnknownRequirement unknown = report.Unknown.Single();
        Assert.AreEqual("FR-ZZZ-999", unknown.Id);
        Assert.AreEqual("Fixture.Tests.AlphaTests.Test2", string.Join("|", unknown.Tests.Select(t => t.Name)));
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void LoadSpec_FixtureRows_CarryPriorityMilestoneAndVerify()
    {
        using RequirementFixture fixture = new();

        Requirement row = fixture.LoadSpec().Requirements.Single(r => r.Id == "FR-AAA-004");

        Assert.AreEqual("P2", row.Priority);
        Assert.AreEqual("M0–M3", row.Milestone);
        Assert.AreEqual("R", row.Verify);
        Assert.AreEqual(0, Milestones.Start(row.Milestone));
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void Build_SameTestInTwoAssemblyCopies_CountsOnce()
    {
        using RequirementFixture fixture = new();
        AssemblyScan scan = RequirementScanner.Scan(fixture.AssemblyPath);

        RequirementCoverageReport report = PowerSharp.Coverage.RequirementCoverage.Build(fixture.LoadSpec().Requirements, [.. scan.Tests, .. scan.Tests], 1, scan.TestCount);

        Assert.AreEqual(3, TestsOf(report, "FR-AAA-001").Length);
        Assert.AreEqual(5, report.TestsWithRequirements);
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void RenderMarkdown_FixtureReport_MatchesTheGoldenFile()
    {
        using RequirementFixture fixture = new();

        string markdown = PowerSharp.Coverage.RequirementCoverage.RenderMarkdown(fixture.Build(), "Requirement coverage", dueBy: null, maxListed: 500, detail: true);

        Snapshot.Match(markdown, extension: ".md");
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void RenderJson_FixtureReport_MatchesTheGoldenFile()
    {
        using RequirementFixture fixture = new();

        string json = PowerSharp.Coverage.RequirementCoverage.RenderJson(fixture.Build(), dueBy: null);

        Snapshot.Match(json, extension: ".json");
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void RenderJson_FixtureReport_HasTheDocumentedShape()
    {
        using RequirementFixture fixture = new();

        string json = PowerSharp.Coverage.RequirementCoverage.RenderJson(fixture.Build(), dueBy: 2);

        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        Assert.AreEqual(PowerSharp.Coverage.RequirementCoverage.Schema, root.GetProperty("schema").GetString());
        Assert.AreEqual(7, root.GetProperty("summary").GetProperty("requirements").GetInt32());
        Assert.AreEqual(3, root.GetProperty("summary").GetProperty("withTests").GetInt32());
        Assert.AreEqual(2, root.GetProperty("summary").GetProperty("p0DueBy").GetInt32());
        Assert.AreEqual("FR-AAA-002", string.Join("|", root.GetProperty("p0WithoutTests").EnumerateArray().Select(e => e.GetString())));
        JsonElement alpha = root.GetProperty("chapters").EnumerateArray().First();
        Assert.AreEqual("01-alpha", alpha.GetProperty("chapter").GetString());
        Assert.AreEqual(2, alpha.GetProperty("P0").GetProperty("total").GetInt32());
        Assert.AreEqual(1, alpha.GetProperty("P0").GetProperty("withTests").GetInt32());
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void Render_TwiceFromTheSameInputs_IsByteIdentical()
    {
        using RequirementFixture first = new();
        using RequirementFixture second = new();

        Assert.AreEqual(
            PowerSharp.Coverage.RequirementCoverage.RenderMarkdown(first.Build(), "T", null, 500, detail: true),
            PowerSharp.Coverage.RequirementCoverage.RenderMarkdown(second.Build(), "T", null, 500, detail: true));
        Assert.AreEqual(
            PowerSharp.Coverage.RequirementCoverage.RenderJson(first.Build(), null),
            PowerSharp.Coverage.RequirementCoverage.RenderJson(second.Build(), null));
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void RenderMarkdown_MoreP0GapsThanTheLimit_SaysHowManyAreOnlyInTheJson()
    {
        using RequirementFixture fixture = new();

        string markdown = PowerSharp.Coverage.RequirementCoverage.RenderMarkdown(fixture.Build(), "R", dueBy: null, maxListed: 1, detail: false);

        StringAssert.Contains(markdown, "`FR-AAA-002`");
        Assert.IsFalse(markdown.Contains("`FR-BBB-002`", StringComparison.Ordinal));
        StringAssert.Contains(markdown, "1 more are in the JSON report.");
        Assert.IsFalse(markdown.Contains("Tests per requirement", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("M7", 7)]
    [DataRow("M2–M4", 2)]
    [DataRow("M0..M3", 0)]
    [DataRow(" M5 ", 5)]
    [DataRow("M2-M4", 2)]
    public void Milestones_Start_ReadsTheFirstMilestone(string text, int expected)
    {
        Assert.AreEqual(expected, Milestones.Start(text));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("later")]
    [DataRow("7")]
    public void Milestones_Start_NotAMilestone_IsNull(string? text)
    {
        Assert.IsNull(Milestones.Start(text));
    }
}
