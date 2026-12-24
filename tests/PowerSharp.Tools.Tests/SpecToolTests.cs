using System.Text.Json;
using PowerSharp.SpecTool;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of powersharp-spec (T00.03.01, FR-GEN-004). Each rule has a fixture under Fixtures/: Valid is a clean
/// mini repository and every other folder overlays the files that break one group of rules.
/// </summary>
[TestClass]
public sealed class SpecToolTests
{
    [TestMethod]
    public void Version_PrintsTheNameAndExitsZero()
    {
        using StringWriter output = new() { NewLine = "\n" };
        using StringWriter error = new() { NewLine = "\n" };

        Assert.AreEqual(0, Cli.Run(["--version"], output, error, Path.GetTempPath()));
        Assert.StartsWith("powersharp-spec ", output.ToString());
    }

    [TestMethod]
    public void SpecValidate_ValidFixture_IsClean()
    {
        using var repo = FixtureRepository.Create();

        CliResult result = repo.Run("spec", "validate");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.AreEqual("spec validate: 3 chapters, 13 requirement rows, 0 errors.", result.Lines[^1]);
    }

    [TestMethod]
    public void SpecValidate_BrokenRows_ReportsEachRule()
    {
        using var repo = FixtureRepository.Create("SpecErrors");

        CliResult result = repo.Run("spec", "validate");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        string file = "docs/spec/02-platform.md";
        Assert.Contains($"{file}(10): error SPEC002: requirement row FR-PLT-002 has 4 columns", result.Output);
        Assert.Contains($"{file}(11): error SPEC003: FR-PLT-03: the number must have exactly three digits", result.Output);
        Assert.Contains($"{file}(12): error SPEC003: XR-PLT-004: unknown requirement kind 'XR'", result.Output);
        Assert.Contains($"{file}(13): error SPEC004: FR-GEN-005: area code GEN does not match the chapter's area code PLT", result.Output);
        Assert.Contains($"{file}(14): error SPEC005: duplicate requirement ID FR-PLT-001 (first defined at {file}(9))", result.Output);
        Assert.Contains($"{file}(15): error SPEC006: FR-PLT-007: priority 'P4'", result.Output);
        Assert.Contains($"{file}(16): error SPEC007: FR-PLT-008: milestone 'M8'", result.Output);
        Assert.Contains($"{file}(17): error SPEC007: FR-PLT-009: milestone range 'M3–M1'", result.Output);
        Assert.DoesNotContain($"{file}(18)", result.Output, "M1–M3 is a valid milestone range");
        Assert.Contains($"{file}(19): error SPEC008: FR-PLT-011: verify method 'X'", result.Output);
        Assert.Contains($"{file}(20): error SPEC009: FR-PLT-012: the requirement text has no RFC 2119 keyword", result.Output);
        Assert.Contains($"{file}(21): error SPEC008: FR-PLT-013: verify method 'U' is listed twice", result.Output);
        Assert.AreEqual("spec validate: 3 chapters, 24 requirement rows, 11 errors.", result.Lines[^1]);
    }

    [TestMethod]
    public void SpecValidate_CodeFencesAndOtherTables_AreIgnored()
    {
        using var repo = FixtureRepository.Create();
        SpecDocument spec = SpecParser.Load(new RepositoryLayout(repo.Root));

        Assert.IsFalse(spec.Defines("FR-ARC-999"), "rows inside a code fence are not requirements");
        Assert.IsFalse(spec.Defines("INV-GEN-1"), "tables without the requirement header are not requirement tables");
        Assert.IsTrue(spec.Defines("SR-ARC-001"));
        Assert.AreEqual(13, spec.RequirementRowCount);
    }

    [TestMethod]
    public void SpecCoverage_ValidFixture_CoversEveryTypeAndSkipsPowerSharpOnlyRows()
    {
        using var repo = FixtureRepository.Create();

        CliResult result = repo.Run("spec", "coverage");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.AreEqual(
            "spec coverage: 4 inventoried types, 4 covered (100.0%), 0 missing; 5 coverage rows (2 PowerSharp-only), 0 names not in the inventory.",
            result.Lines[^1]);
    }

    [TestMethod]
    public void SpecCoverage_ExtractsNamesFromFirstColumn()
    {
        using var repo = FixtureRepository.Create();
        SpecDocument spec = SpecParser.Load(new RepositoryLayout(repo.Root));

        CoverageRow[] rows = [.. spec.CoverageRows];

        Assert.HasCount(5, rows);
        Assert.AreEqual("Presentation|IPresentation", string.Join('|', rows[0].Names), "backticks and commas are handled");
        Assert.IsTrue(rows[2].PowerSharpOnly, "an em dash marks a PowerSharp-only row");
        Assert.AreEqual("Export.MarkdownSaveOptions+MarkdownImageSavingHandler", string.Join('|', rows[3].Names), "the Aspose.Slides. prefix is stripped");
        Assert.IsTrue(rows[4].PowerSharpOnly, "n/a marks a PowerSharp-only row");
    }

    [TestMethod]
    public void SpecCoverage_GapsAndUnknownNames_FailAndListMissing()
    {
        using var repo = FixtureRepository.Create("CoverageGaps");

        CliResult withoutList = repo.Run("spec", "coverage");
        CliResult withList = repo.Run("spec", "coverage", "--missing");

        Assert.AreEqual(Cli.ValidationFailed, withoutList.ExitCode);
        Assert.DoesNotContain("missing: Charts.IChartTitle", withoutList.Output);
        Assert.Contains("Run with --missing", withoutList.Output);
        Assert.Contains("docs/spec/02-platform.md(16): error COV001: coverage row names 'Export.NotInInventory'", withList.Output);
        Assert.Contains("missing: Charts.IChartTitle", withList.Output);
        Assert.Contains("5 inventoried types, 4 covered (80.0%), 1 missing", withList.Output);
    }

    [TestMethod]
    public void SpecCoverage_ThreeTypeInventoryCoveringTwo_FailsListsTheThirdAndReportsPercent()
    {
        using var repo = FixtureRepository.Create("CoverageGate");

        CliResult result = repo.Run("spec", "coverage", "--missing");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, "coverage below 100% fails the gate (T00.03.03)");
        Assert.Contains("missing: Charts.IChartSeries", result.Output);
        Assert.DoesNotContain("missing: Presentation", result.Output);
        Assert.DoesNotContain("missing: IPresentation", result.Output);
        Assert.AreEqual(
            "spec coverage: 3 inventoried types, 2 covered (66.6%), 1 missing; 3 coverage rows (2 PowerSharp-only), 0 names not in the inventory.",
            result.Lines[^1],
            "the percentage is rounded down so that 99.99% never reads as 100.0%");
    }

    [TestMethod]
    public void SpecCoverage_EveryTypeCoveredButOneUnknownName_StillFails()
    {
        using var repo = FixtureRepository.Create("CoverageGate");
        string path = Path.Combine(repo.Root, "docs", "spec", "02-platform.md");
        File.WriteAllText(path, File.ReadAllText(path).Replace("| n/a | `BuildInfo`", "| Charts.IChartSeries, Charts.Bogus | `BuildInfo`", StringComparison.Ordinal));

        CliResult result = repo.Run("spec", "coverage");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains("docs/spec/02-platform.md(16): error COV001: coverage row names 'Charts.Bogus'", result.Output);
        Assert.Contains("3 inventoried types, 3 covered (100.0%), 0 missing", result.Output);
        Assert.Contains("1 names not in the inventory", result.Output);
    }

    [TestMethod]
    public void SpecValidate_UnmatchedCitations_ReportsCit001WithFileAndLine()
    {
        using var repo = FixtureRepository.Create("Citations");

        CliResult result = repo.Run("spec", "validate");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        string file = "docs/spec/adr/0001-fixture-citations.md";
        string tail = " matches no key in docs/standards/README.md; add the standard to the index or correct the citation";
        Assert.Contains($"{file}(8): error CIT001: citation 'ECMA-376-9:2016'" + tail, result.Output);
        Assert.Contains($"{file}(9): error CIT001: citation 'ISO 32000-3'" + tail, result.Output, "a part number continues the citation, so key 'ISO 32000' does not accept it");
        Assert.Contains($"{file}(10): error CIT001: citation 'ISO 99999-1'" + tail, result.Output);
        Assert.Contains($"{file}(11): error CIT001: citation '[MS-NOSUCH]'" + tail, result.Output);
        Assert.Contains($"{file}(12): error CIT001: citation 'ISO/IEC 29500-5'" + tail, result.Output);
        Assert.DoesNotContain($"{file}(3)", result.Output, "section suffixes do not matter");
        Assert.DoesNotContain($"{file}(4)", result.Output, "edition suffixes after a key are accepted");
        Assert.DoesNotContain($"{file}(15)", result.Output, "fenced code is skipped");
        Assert.DoesNotContain($"{file}(18)", result.Output, "AISO 12345 and XECMA-376 are not citations");
        Assert.AreEqual("spec validate: 3 chapters, 13 requirement rows, 5 errors.", result.Lines[^1]);
    }

    [TestMethod]
    public void SpecValidate_ValidFixture_HasNoCitationErrors()
    {
        using var repo = FixtureRepository.Create();
        string path = Path.Combine(repo.Root, "docs", "spec", "02-platform.md");
        File.AppendAllText(path, "\nThe package follows ECMA-376-1:2016 §20.1.2.3.14 and [MS-PPTX].\n");

        CliResult result = repo.Run("spec", "validate");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.DoesNotContain("CIT", result.Output);
    }

    [TestMethod]
    public void SpecValidate_MissingStandardsIndex_ReportsCit002()
    {
        using var repo = FixtureRepository.Create();
        File.Delete(Path.Combine(repo.Root, "docs", "standards", "README.md"));

        CliResult result = repo.Run("spec", "validate");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains("docs/standards/README.md: error CIT002: the standards index is missing", result.Output);
    }

    [TestMethod]
    public void SpecValidate_StandardsIndexWithoutKeys_ReportsCit002()
    {
        using var repo = FixtureRepository.Create();
        File.WriteAllText(Path.Combine(repo.Root, "docs", "standards", "README.md"), "# Index\n\n| Title | Fetch |\n|---|---|\n| `ECMA-376` | yes |\n");

        CliResult result = repo.Run("spec", "validate");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains("docs/standards/README.md: error CIT002: the standards index has no table with a 'Key(s)' column", result.Output);
    }

    [TestMethod]
    public void Citations_Extract_FindsEveryFormWithItsSectionSuffix()
    {
        string[] lines =
        [
            "See ECMA-376-1:2016 §20.1.2.3.14 and `ECMA-376-2` for packaging.",
            "No citation here, only ISO and ECMA words.",
            "ISO/IEC 29500-4:2016, ISO 32000-2 §8.7.4.5, ISO/CIE 11664-4:2019 and ISO 80000-2:2019.",
            "| [MS-PPTX] §2.3 | [[MS-ODRAWXML]](https://example.test) | [MS-OE376]. |",
            "```",
            "ECMA-999 inside a fence",
            "```",
            "AISO 12345 and XECMA-376 follow a letter, but the-ISO 32000 follows a hyphen.",
        ];

        IReadOnlyList<Citation> found = Citations.Extract(lines);

        string[] expected =
        [
            "1:ECMA-376-1:2016", "1:ECMA-376-2",
            "3:ISO/IEC 29500-4:2016", "3:ISO 32000-2", "3:ISO/CIE 11664-4:2019", "3:ISO 80000-2:2019",
            "4:[MS-PPTX]", "4:[MS-ODRAWXML]", "4:[MS-OE376]",
            "8:ISO 32000",
        ];
        CollectionAssert.AreEqual(expected, found.Select(c => $"{c.Line}:{c.Text}").ToArray());
        Assert.StartsWith("ECMA-376-1:2016 §20.1.2.3.14 and", found[0].Tail, "the tail keeps the section suffix");
        Assert.StartsWith("ISO 32000-2 §8.7.4.5", found[3].Tail, "a non-breaking space counts as a space");
    }

    [TestMethod]
    public void StandardsIndex_Matches_UsesKeyPrefixWithBoundaries()
    {
        var index = new StandardsIndex(["ECMA-376", "ECMA-376-1:2016", "ECMA-376-1", "ISO 32000", "ISO/IEC 29500", "[MS-PPTX]"]);

        Assert.IsTrue(index.Matches("ECMA-376-1:2016 §20.1.2.3.14"), "a section suffix after the key is fine");
        Assert.IsTrue(index.Matches("ECMA-376 5th edition"));
        Assert.IsTrue(index.Matches("ECMA-376-1:2021"), "an edition suffix after a key is fine");
        Assert.IsTrue(index.Matches("ISO/IEC 29500:2016 with amendments"));
        Assert.IsTrue(index.Matches("ISO 32000."), "the end of a sentence is a boundary");
        Assert.IsTrue(index.Matches("[MS-PPTX]"), "a key may end the line");
        Assert.IsFalse(index.Matches("ECMA-376-9:2016"), "a different part number is a different standard");
        Assert.IsFalse(index.Matches("ISO 32000-3"));
        Assert.IsFalse(index.Matches("ISO 320001"), "the key must end at a boundary");
        Assert.IsFalse(index.Matches("ISO 3200"), "a shorter number is not the key");
        Assert.IsFalse(index.Matches("[MS-PPT]"));
    }

    [TestMethod]
    public void StandardsIndex_Read_TakesBacktickedKeysOfKeyTablesOnly()
    {
        using var repo = FixtureRepository.Create();

        var index = StandardsIndex.Read(Path.Combine(repo.Root, "docs", "standards", "README.md"));

        string[] expected =
        [
            "ECMA-376", "ECMA-376-1", "ECMA-376-1:2006", "ECMA-376-1:2016", "ISO 32000", "ISO 32000-2", "ISO 32000-2:2020",
            "ISO/CIE 11664-4:2019", "ISO/IEC 29500", "ISO/IEC 29500-1:2016", "[MS-PPTX]",
        ];
        CollectionAssert.AreEqual(expected, index.Keys.ToArray(), "the literature table has no 'Key(s)' header, so ECMA-999 is not a key");
    }

    [TestMethod]
    public void BacklogValidate_ValidFixture_IsClean()
    {
        using var repo = FixtureRepository.Create();

        CliResult result = repo.Run("backlog", "validate");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.AreEqual("backlog validate: 2 epics, 4 stories, 10 tasks, 0 errors.", result.Lines[^1]);
    }

    [TestMethod]
    public void BacklogValidate_FormatErrors_ReportsEachRule()
    {
        using var repo = FixtureRepository.Create("BacklogFormat");

        CliResult result = repo.Run("backlog", "validate");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        string file = "docs/backlog/E01-architecture.md";
        Assert.Contains($"{file}(51): error BL001: heading 'T01.01.03 - Hyphen instead of an em dash' must separate the ID and the title with ' — '", result.Output);
        Assert.Contains($"{file}(42): error BL002: T01.01.01: required field 'Tests' is missing", result.Output);
        Assert.Contains($"{file}(35): error BL003: T01.01.01: unknown field 'Owner' for a task", result.Output);
        Assert.Contains($"{file}(22): error BL004: S01.01: status 'started'", result.Output);
        Assert.Contains($"{file}(34): error BL005: T01.01.01: estimate 'XL'", result.Output);
        Assert.Contains($"{file}(72): error BL006: T01.03.01: task does not belong to story S01.02", result.Output);
        Assert.Contains($"{file}(42): error BL007: duplicate ID T01.01.01 (first defined at {file}(31))", result.Output);
        Assert.Contains($"{file}(23): error BL008: S01.01: milestone 'M9'", result.Output);
        Assert.Contains($"{file}(36): error BL009: T01.01.01 depends on T01.09.09, which does not exist", result.Output);
        Assert.Contains($"{file}(36): error BL009: T01.01.01: dependency 'nonsense' is not an epic, story or task ID", result.Output);
    }

    [TestMethod]
    public void BacklogValidate_RequirementReferences_ChecksIdsAndRanges()
    {
        using var valid = FixtureRepository.Create();
        using var broken = FixtureRepository.Create("BacklogFormat");

        CliResult clean = valid.Run("backlog", "validate");
        CliResult result = broken.Run("backlog", "validate");

        Assert.DoesNotContain("BL010", clean.Output, "FR-GEN-001..003 and FR-ARC-010..012 are valid ranges");
        string prefix = "docs/backlog/E01-architecture.md(37): error BL010: T01.01.01: ";
        Assert.Contains(prefix + "cites FR-ARC-099, which is not defined in the spec", result.Output);
        Assert.Contains(prefix + "range FR-ARC-010..019 ends at FR-ARC-019, which is not defined in the spec", result.Output);
        Assert.Contains(prefix + "range FR-ARC-012..010 must run from a lower to a higher number", result.Output);
        Assert.Contains(prefix + "'not-a-requirement' is not a requirement ID", result.Output);
    }

    [TestMethod]
    public void BacklogValidate_OverridesEarlierOrHigherThanStory_AreErrors()
    {
        using var repo = FixtureRepository.Create("Overrides");

        CliResult result = repo.Run("backlog", "validate");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains("docs/backlog/E00-program.md(109): error BL011: T00.02.02: milestone override M0 is earlier than its story's milestone M1", result.Output);
        Assert.Contains("docs/backlog/E00-program.md(110): error BL012: T00.02.02: priority override P0 ranks higher than its story's priority P1", result.Output);
        Assert.AreEqual("backlog validate: 2 epics, 4 stories, 10 tasks, 2 errors.", result.Lines[^1]);
    }

    [TestMethod]
    public void BacklogValidate_EpicMilestonesMismatch_ListsMissingAndUnused()
    {
        using var repo = FixtureRepository.Create("EpicMilestones");

        CliResult result = repo.Run("backlog", "validate");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains("docs/backlog/E01-architecture.md(4): error BL013: E01: Milestones must list exactly the milestones its stories and task overrides use (M1, M2): missing M2; not used M5", result.Output);
    }

    [TestMethod]
    public void BacklogValidate_Cycle_PrintsLoopWithLines()
    {
        using var repo = FixtureRepository.Create("Cycle");

        CliResult result = repo.Run("backlog", "validate");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains("docs/backlog/E01-architecture.md(66): error BL014: dependency cycle: T01.02.01 -> T01.02.02 -> T01.02.01", result.Output);
        Assert.Contains("T01.02.01 waits on T01.02.02: task T01.02.01 depends on T01.02.02 (docs/backlog/E01-architecture.md(66))", result.Output);
        Assert.Contains("T01.02.02 waits on T01.02.01: task T01.02.02 depends on T01.02.01 (docs/backlog/E01-architecture.md(76))", result.Output);
    }

    [TestMethod]
    public void BacklogValidate_StoryToTaskDeadlock_PrintsLoopThroughStoryDependency()
    {
        using var repo = FixtureRepository.Create("StoryTaskDeadlock");

        CliResult result = repo.Run("backlog", "validate");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.DoesNotContain("BL014", result.Output, "no cycle exists among the explicit dependencies");
        Assert.Contains("docs/backlog/E01-architecture.md(25): error BL015: readiness deadlock: T01.01.01 -> T01.02.01 -> T01.01.01", result.Output);
        Assert.Contains("T01.01.01 waits on T01.02.01: story S01.01 depends on S01.02 (docs/backlog/E01-architecture.md(25))", result.Output);
        Assert.Contains("T01.02.01 waits on T01.01.01: task T01.02.01 depends on T01.01.01 (docs/backlog/E01-architecture.md(66))", result.Output);
    }

    [TestMethod]
    public void BacklogValidate_MilestoneInversionThroughEpicDependency_IsReported()
    {
        using var repo = FixtureRepository.Create("InversionViaEpic");

        CliResult result = repo.Run("backlog", "validate");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains("docs/backlog/E00-program.md(27): error BL016: milestone inversion: S00.01 (M0) waits on E01, which finishes in M2", result.Output);
        Assert.AreEqual("backlog validate: 2 epics, 4 stories, 10 tasks, 1 errors.", result.Lines[^1]);
    }

    [TestMethod]
    public void BacklogValidate_EpicOwnDependsOn_NeverFormsCycleOrDeadlock()
    {
        using var repo = FixtureRepository.Create();
        string path = Path.Combine(repo.BacklogDirectory, "E00-program.md");
        File.WriteAllText(path, File.ReadAllText(path).Replace("- Depends on: none\n- Goal:", "- Depends on: E01\n- Goal:", StringComparison.Ordinal));

        CliResult result = repo.Run("backlog", "validate");

        Assert.AreEqual(Cli.Success, result.ExitCode, "E00 and E01 name each other only on their epic lines:\n" + result.Output);
    }

    [TestMethod]
    public void BacklogValidate_WithFiles_ReportsOnlyThoseFiles()
    {
        using var repo = FixtureRepository.Create("BacklogFormat");
        string e00 = Path.Combine(repo.BacklogDirectory, "E00-program.md");
        string e01 = Path.Combine(repo.BacklogDirectory, "E01-architecture.md");

        CliResult onlyE00 = repo.Run("backlog", "validate", e00);
        CliResult onlyE01 = repo.Run("backlog", "validate", e01);

        Assert.AreEqual(Cli.Success, onlyE00.ExitCode, onlyE00.Output);
        Assert.AreEqual(Cli.ValidationFailed, onlyE01.ExitCode);
        Assert.DoesNotContain("E00-program.md(", onlyE01.Output);
    }

    [TestMethod]
    public void BacklogReady_OrdersByMilestonePriorityAndId_AndInheritsStoryDependencies()
    {
        using var repo = FixtureRepository.Create();

        CliResult result = repo.Run("backlog", "ready");

        Assert.AreEqual(Cli.Success, result.ExitCode);
        Assert.AreEqual(
            """
            T00.01.02 (M0, P0, S) — Ready task
            T00.01.05 (M0, P0, L) — Second ready P0 task
            T00.01.03 (M0, P1, M) — Ready task with a lower priority
            T01.02.01 (M1, P0, M) — Ready in a later milestone

            """.ReplaceLineEndings("\n"),
            result.Output,
            "T00.02.01 waits on S00.01 through its story, T01.01.01 on epic E00, T00.01.04 is blocked");
    }

    [TestMethod]
    public void BacklogReady_Top_LimitsTheList()
    {
        using var repo = FixtureRepository.Create();

        CliResult result = repo.Run("backlog", "ready", "--top", "2");

        Assert.AreEqual("T00.01.02 (M0, P0, S) — Ready task\nT00.01.05 (M0, P0, L) — Second ready P0 task\n", result.Output);
    }

    [TestMethod]
    public void BacklogReady_DoneStoryDependency_ReleasesInheritingTasks()
    {
        using var repo = FixtureRepository.Create();
        string path = Path.Combine(repo.BacklogDirectory, "E00-program.md");
        string text = File.ReadAllText(path);
        text = text.Replace("- Status: todo\n- Estimate: S\n- Depends on: T00.01.01", "- Status: done\n- Estimate: S\n- Depends on: T00.01.01", StringComparison.Ordinal);
        text = text.Replace("- Status: todo\n- Priority: P1\n- Estimate: M", "- Status: done\n- Priority: P1\n- Estimate: M", StringComparison.Ordinal);
        text = text.Replace("- Status: blocked (waiting on decision D-001)", "- Status: wont-do (not needed)", StringComparison.Ordinal);
        text = text.Replace("- Status: todo\n- Estimate: L", "- Status: done\n- Estimate: L", StringComparison.Ordinal);
        File.WriteAllText(path, text);

        CliResult result = repo.Run("backlog", "ready");

        Assert.Contains("T00.02.01 (M1, P1, S) — Waits on its story's dependency", result.Output);
        Assert.DoesNotContain("T01.01.01", result.Output, "E00 still has the in-progress task T00.02.02");
    }

    [TestMethod]
    public void BacklogStatus_WritesStatusMarkdown()
    {
        using var repo = FixtureRepository.Create();

        CliResult result = repo.Run("backlog", "status");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Error);
        string expected = """
            <!-- GENERATED by the spec tool (`powersharp-spec backlog status`, E00 T00.03.01). Do not edit by hand. -->
            # Backlog status

            | Epic | Title | Stories | Tasks | Done | In progress | Blocked | Est. (task-days) |
            |---|---|---|---|---|---|---|---|
            | [E00](E00-program.md) | Program | 2 | 7 | 1 | 1 | 1 | 8.8 |
            | [E01](E01-architecture.md) | Architecture | 2 | 3 | 0 | 0 | 0 | 3.3 |
            | **Total** | | 4 | 10 | 1 | 1 | 1 | 12 |

            Requirements defined in the spec: 13.

            ## Next ready tasks

            - T00.01.02 (M0, P0, S) — Ready task
            - T00.01.05 (M0, P0, L) — Second ready P0 task
            - T00.01.03 (M0, P1, M) — Ready task with a lower priority
            - T01.02.01 (M1, P0, M) — Ready in a later milestone

            """;
        Assert.AreEqual(expected.ReplaceLineEndings("\n"), repo.ReadText("docs/backlog/STATUS.md"));
    }

    [TestMethod]
    public void BacklogStatus_WritesIndexWithInheritedAndOverriddenValues()
    {
        using var repo = FixtureRepository.Create();

        repo.Run("backlog", "status");
        byte[] bytes = File.ReadAllBytes(Path.Combine(repo.BacklogDirectory, "index.json"));
        using var index = JsonDocument.Parse(bytes);
        var byId = index.RootElement.EnumerateArray().ToDictionary(e => e.GetProperty("id").GetString()!);

        Assert.HasCount(16, byId);
        Assert.AreEqual(string.Empty, byId["E00"].GetProperty("milestone").GetString(), "epics have no single milestone");
        Assert.AreEqual(JsonValueKind.Null, byId["E00"].GetProperty("parent").ValueKind);
        Assert.AreEqual("M1", byId["T00.02.01"].GetProperty("milestone").GetString(), "inherited from S00.02");
        Assert.AreEqual("P1", byId["T00.02.01"].GetProperty("priority").GetString(), "inherited from S00.02");
        Assert.AreEqual("M2", byId["T00.02.02"].GetProperty("milestone").GetString(), "task override");
        Assert.AreEqual("P2", byId["T00.02.02"].GetProperty("priority").GetString(), "task override");
        Assert.AreEqual("in-progress", byId["T00.02.02"].GetProperty("status").GetString(), "the note is dropped");
        Assert.AreEqual("blocked", byId["T00.01.04"].GetProperty("status").GetString());
        Assert.AreEqual(JsonValueKind.Null, byId["S00.02"].GetProperty("estimate").ValueKind);
        Assert.AreEqual(0, byId["T00.02.01"].GetProperty("dependsOn").GetArrayLength(), "story dependencies are not copied to tasks");
        Assert.AreEqual("S00.01", byId["S00.02"].GetProperty("dependsOn")[0].GetString());
        Assert.AreEqual("E00-program.md", byId["T00.02.02"].GetProperty("file").GetString());
        Assert.AreEqual(1, byId["E00"].GetProperty("line").GetInt32());
        Assert.DoesNotContain((byte)'\r', bytes, "LF line endings only");
        Assert.AreNotEqual((byte)'\n', bytes[^1], "no trailing newline, like the prototype output");
        Assert.Contains("\"title\": \"Second ready P0 task\"", System.Text.Encoding.UTF8.GetString(bytes));
    }

    [TestMethod]
    public void BacklogStatus_IsDeterministic()
    {
        using var repo = FixtureRepository.Create();

        repo.Run("backlog", "status");
        byte[] status1 = File.ReadAllBytes(Path.Combine(repo.BacklogDirectory, "STATUS.md"));
        byte[] index1 = File.ReadAllBytes(Path.Combine(repo.BacklogDirectory, "index.json"));
        repo.Run("backlog", "status");

        CollectionAssert.AreEqual(status1, File.ReadAllBytes(Path.Combine(repo.BacklogDirectory, "STATUS.md")));
        CollectionAssert.AreEqual(index1, File.ReadAllBytes(Path.Combine(repo.BacklogDirectory, "index.json")));
    }

    [TestMethod]
    public void StatusReport_EstimateDaysAndRounding_MatchThePrototype()
    {
        Assert.AreEqual(0.25m, StatusReport.EstimateDays("XS"));
        Assert.AreEqual(1m, StatusReport.EstimateDays("S"));
        Assert.AreEqual(2m, StatusReport.EstimateDays("M"));
        Assert.AreEqual(4m, StatusReport.EstimateDays("L"));
        Assert.AreEqual("134.3", StatusReport.FormatDays(134.25m), "half rounds away from zero");
        Assert.AreEqual("13", StatusReport.FormatDays(13m));
        Assert.AreEqual("39.5", StatusReport.FormatDays(39.5m));
    }

    [TestMethod]
    public void Cli_BadArguments_ReturnUsageError()
    {
        using var repo = FixtureRepository.Create();

        Assert.AreEqual(Cli.UsageError, repo.Run("backlog", "frobnicate").ExitCode);
        Assert.AreEqual(Cli.UsageError, repo.Run("backlog", "ready", "--top", "zero").ExitCode);
        Assert.AreEqual(Cli.UsageError, repo.Run("spec", "validate", "--bogus").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Run("help").ExitCode);
    }

    [TestMethod]
    public void MarkdownText_SplitRow_HandlesEscapedPipes()
    {
        IReadOnlyList<string> cells = MarkdownText.SplitRow("| FR-X-001 | a \\| b | P0 |");

        Assert.AreEqual("FR-X-001/a | b/P0", string.Join('/', cells));
    }
}
