using PowerSharp.SpecTool;

namespace PowerSharp.Tools.Tests;

/// <summary>Tests of the open-question check of <c>spec validate</c> (T00.02.02, FR-GEN-003).</summary>
[TestClass]
public sealed class OpenQuestionsTests
{
    private const string Chapter = "docs/spec/01-architecture.md";

    [TestMethod]
    public void SpecValidate_ValidFixture_HasNoOpenQuestionFindings()
    {
        using var repo = FixtureRepository.Create();

        CliResult result = repo.Run("spec", "validate");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.DoesNotContain("OQ0", result.Output);
        Assert.AreEqual("spec validate: 3 chapters, 13 requirement rows, 0 errors.", result.Lines[^1]);
    }

    [TestMethod]
    public void SpecValidate_UntrackedQuestions_WarnsAndUnknownDecisionFails()
    {
        using var repo = FixtureRepository.Create("OpenQuestions");

        CliResult result = repo.Run("spec", "validate");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, "an unknown D-number is an error");
        Assert.Contains($"{Chapter}(40): error OQ002: open question 4 cites D-999, which docs/decisions.md does not define", result.Output);
        Assert.Contains($"{Chapter}(39): warning OQ001: open question 3 needs the owner or counsel but has no 'D-' link", result.Output);
        Assert.Contains($"{Chapter}(44): warning OQ001: open question 7 has no 'D-' link and is not marked decided or resolved", result.Output);
        Assert.Contains($"{Chapter}(45): warning OQ001: open question 8 needs the owner or counsel but has no 'D-' link", result.Output, "naming an epic does not replace a decision when counsel must confirm");
        Assert.Contains($"{Chapter}(46): warning OQ001: open question 9 has no 'D-' link and is not marked decided or resolved", result.Output);
        foreach (int line in new[] { 37, 38, 41, 42, 47, 50, 55 })
        {
            Assert.DoesNotContain($"{Chapter}({line})", result.Output, $"line {line} is tracked, decided, a continuation, in a fence or outside the section");
        }

        Assert.AreEqual("spec validate: 3 chapters, 13 requirement rows, 1 errors, 4 warnings.", result.Lines[^1]);
    }

    [TestMethod]
    public void SpecValidate_OnlyWarnings_KeepsExitCodeZero()
    {
        using var repo = FixtureRepository.Create("OpenQuestions");
        string path = Path.Combine(repo.Root, "docs", "spec", "01-architecture.md");
        File.WriteAllText(path, File.ReadAllText(path).Replace("D-999", "D-003", StringComparison.Ordinal));

        CliResult result = repo.Run("spec", "validate");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.DoesNotContain("error", result.Output.Replace("0 errors", string.Empty, StringComparison.Ordinal));
        Assert.AreEqual("spec validate: 3 chapters, 13 requirement rows, 0 errors, 4 warnings.", result.Lines[^1]);
    }

    [TestMethod]
    public void SpecValidate_MissingDecisionsFile_MakesEveryCitedDecisionAnError()
    {
        using var repo = FixtureRepository.Create("OpenQuestions");
        File.Delete(Path.Combine(repo.Root, "docs", "decisions.md"));

        CliResult result = repo.Run("spec", "validate");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains($"{Chapter}(38): error OQ002: open question 2 cites D-001, which docs/decisions.md does not define", result.Output);
        Assert.Contains($"{Chapter}(47): error OQ002: open question 10 cites D-001, which docs/decisions.md does not define", result.Output);
    }

    [TestMethod]
    public void OpenQuestions_Extract_ReadsNumberedItemsOfTheSectionOnly()
    {
        string[] lines =
        [
            "# 99. Chapter",
            "1. Not in the section.",
            "## 13. Open questions",
            "",
            "1. **First.** Proposed default: x.",
            "   Continues here. Tracked as D-001.",
            "2. Second.",
            "",
            "```",
            "3. Fenced.",
            "```",
            "10. Tenth, with two digits.",
            "## 14. Next section",
            "1. Outside again.",
            "## Open questions",
            "1. Unnumbered heading is accepted.",
        ];

        IReadOnlyList<OpenQuestion> items = OpenQuestions.Extract(lines);

        string[] expected =
        [
            "5:1:**First.** Proposed default: x. Continues here. Tracked as D-001.",
            "7:2:Second.",
            "12:10:Tenth, with two digits.",
            "16:1:Unnumbered heading is accepted.",
        ];
        CollectionAssert.AreEqual(expected, items.Select(i => $"{i.Line}:{i.Number}:{i.Text}").ToArray());
    }

    [TestMethod]
    public void OpenQuestions_ReadDecisionIds_TakesTableRowsOnly()
    {
        using var repo = FixtureRepository.Create("OpenQuestions");

        HashSet<string> ids = OpenQuestions.ReadDecisionIds(Path.Combine(repo.Root, "docs", "decisions.md"));

        string[] expected = ["D-001", "D-002", "D-003"];
        CollectionAssert.AreEquivalent(expected, ids.ToArray(), "D-999 appears only in prose");
        Assert.IsEmpty(OpenQuestions.ReadDecisionIds(Path.Combine(repo.Root, "docs", "missing.md")));
    }
}
