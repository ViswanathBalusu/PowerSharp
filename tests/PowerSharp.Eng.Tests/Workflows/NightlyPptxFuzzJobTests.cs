// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T21.18.02 and TR-PPTX-012: the <c>fuzz-pptx-reader</c> job of the real <c>nightly</c> workflow runs the target <c>pptx-reader</c> for a fixed
/// time (at least the 10 minutes of FR-TST-218), from the committed seeds and the corpus of the nights before, lets the campaign minimize and
/// store the findings in a private folder, fails the night on a finding, and publishes counts only. The whole workflow still passes the lint.
/// </summary>
[TestClass]
public sealed class NightlyPptxFuzzJobTests
{
    private const string WorkflowPath = ".github/workflows/nightly.yml";

    private static readonly string[] s_stepsWithAToken = ["List the reports that exist", "Open the reports"];

    private static readonly string[] s_reportFiles =
    [
        "${{ env.FUZZ_DIR }}/report/campaign.json",
        "${{ env.FUZZ_DIR }}/report/campaign.md",
    ];

    private static string Workflow => File.ReadAllText(RepoPaths.Combine(".github", "workflows", "nightly.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

    // The job: from its key to the line before the next line at the indentation of a job (a job key or a comment above the next job).
    private static string Job(string workflow)
    {
        string[] lines = workflow.Split('\n');
        int start = Array.FindIndex(lines, static line => line == "  fuzz-pptx-reader:");
        Assert.IsGreaterThanOrEqualTo(0, start, "the job fuzz-pptx-reader exists");
        int end = Array.FindIndex(lines, start + 1, static line => Regex.IsMatch(line, "^  \\S", RegexOptions.None, TimeSpan.FromSeconds(1)));
        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
    }

    // The steps of the job, each from its "- name:" line to the line before the next step (comments in between belong to the step above).
    private static string[] Steps(string job)
    {
        return [.. job.Split("\n      - name: ").Skip(1).Select(static part => "- name: " + part)];
    }

    private static string StepName(string step)
    {
        int start = "- name: ".Length;
        return step[start..step.IndexOf('\n', StringComparison.Ordinal)];
    }

    [TestMethod]
    public void Nightly_PassesTheWorkflowLint()
    {
        string[] findings = [.. WorkflowLint.CheckText(WorkflowPath, Workflow).Select(static finding => finding.ToString())];

        CollectionAssert.AreEqual(Array.Empty<string>(), findings);
    }

    [TestMethod]
    public void PptxFuzzJob_RunsTheTargetForAFixedTime_FromTheCommittedSeeds()
    {
        string workflow = Workflow;
        string job = Job(workflow);

        StringAssert.Contains(workflow, "fuzz-minutes:", StringComparison.Ordinal);
        StringAssert.Contains(job, "FUZZ_MINUTES: ${{ inputs.fuzz-minutes || '30' }}", StringComparison.Ordinal);
        StringAssert.Contains(job, "PowerSharp.Fuzz.dll campaign --target pptx-reader", StringComparison.Ordinal);
        StringAssert.Contains(job, "--seconds $((FUZZ_MINUTES * 60))", StringComparison.Ordinal);
        StringAssert.Contains(job, "--seeds fuzz/seeds", StringComparison.Ordinal);
        StringAssert.Contains(job, "--findings \"$FUZZ_DIR/store\"", StringComparison.Ordinal);
        StringAssert.Contains(job, "--seed \"$GITHUB_RUN_ID\"", StringComparison.Ordinal);
        Assert.DoesNotContain("--no-minimize", job, "findings are minimized before they are stored");
        Assert.AreEqual(1, Regex.Count(job, "--target ", RegexOptions.None, TimeSpan.FromSeconds(1)), "one target");
        StringAssert.Contains(job, "FUZZ_DIR=$RUNNER_TEMP/powersharp-fuzz-pptx", StringComparison.Ordinal);
    }

    [TestMethod]
    public void PptxFuzzJob_RefusesAnInputOutsideOneToOneHundredTwentyMinutes()
    {
        string job = Job(Workflow);

        StringAssert.Contains(job, "minutes_pattern='^[0-9]+$'", StringComparison.Ordinal);
        StringAssert.Contains(job, "[ \"$FUZZ_MINUTES\" -lt 1 ] || [ \"$FUZZ_MINUTES\" -gt 120 ]", StringComparison.Ordinal);
        StringAssert.Contains(job, "exit 2", StringComparison.Ordinal);
    }

    [TestMethod]
    public void PptxFuzzJob_KeepsItsOwnCorpus_RestoredBeforeTheRun_SavedAfterAFailureToo()
    {
        string job = Job(Workflow);
        string[] lines = job.Split('\n');

        int restore = Array.FindIndex(lines, static line => line.Contains("uses: actions/cache/restore@", StringComparison.Ordinal));
        int run = Array.FindIndex(lines, static line => line.Contains("- name: Run the campaign", StringComparison.Ordinal));
        int save = Array.FindIndex(lines, static line => line.Contains("uses: actions/cache/save@", StringComparison.Ordinal));

        Assert.IsTrue(restore >= 0 && run > restore && save > run, "restore, then the campaign, then save");
        StringAssert.Contains(lines[save - 1], "if: always()", StringComparison.Ordinal);
        StringAssert.Contains(lines[restore + 2], "${{ env.FUZZ_DIR }}/corpus", StringComparison.Ordinal);
        StringAssert.Contains(lines[save + 2], "${{ env.FUZZ_DIR }}/corpus", StringComparison.Ordinal);

        // The restore of fuzz-nightly takes the newest cache entry that starts with "fuzz-corpus-": a prefix of this job must not.
        string[] keys = [.. lines.Select(static line => line.Trim()).Where(static line => line.StartsWith("key: pptx-fuzz-corpus-", StringComparison.Ordinal) || line.StartsWith("pptx-fuzz-corpus-", StringComparison.Ordinal))];
        Assert.HasCount(3, keys);
        Assert.IsFalse(lines.Any(static line => line.Trim().StartsWith("key: fuzz-corpus-", StringComparison.Ordinal) || line.Trim().StartsWith("fuzz-corpus-", StringComparison.Ordinal)), "no key or restore prefix of fuzz-nightly");
    }

    [TestMethod]
    public void PptxFuzzJob_GivesATokenOnlyToTheListAndTheOpenSteps_AndUploadsOnlyTheReportFiles()
    {
        string job = Job(Workflow);

        string[] withToken = [.. Steps(job).Where(static step => step.Contains("${{ secrets", StringComparison.Ordinal) || step.Contains("${{ github.token", StringComparison.Ordinal)).Select(StepName)];
        CollectionAssert.AreEqual(s_stepsWithAToken, withToken);
        int upload = job.IndexOf("uses: actions/upload-artifact@", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, upload);
        string[] paths = [.. job[upload..].Split('\n').Where(static line => line.Contains("/report/", StringComparison.Ordinal)).Select(static line => line.Trim())];
        CollectionAssert.AreEqual(s_reportFiles, paths);
    }

    [TestMethod]
    public void PptxFuzzJob_ReportsTheFindings_AfterTheCampaign_InThreeSteps_AlsoAfterAFailure()
    {
        string job = Job(Workflow);
        string[] steps = Steps(job);
        string[] names = [.. steps.Select(StepName)];

        int run = Array.IndexOf(names, "Run the campaign");
        int list = Array.IndexOf(names, "List the reports that exist");
        int plan = Array.IndexOf(names, "Plan the reports");
        int open = Array.IndexOf(names, "Open the reports");
        int summarize = Array.IndexOf(names, "Summarize the campaign");

        Assert.IsTrue(run >= 0 && list > run && plan > list && open > plan && summarize > open, "campaign, list, plan, open, summary");
        foreach (int index in new[] { list, plan, open, summarize })
        {
            StringAssert.Contains(steps[index], "if: always()", StringComparison.Ordinal);
        }

        StringAssert.Contains(steps[plan], "report-findings --findings \"$FUZZ_DIR/store\" --out \"$FUZZ_DIR/issues\"", StringComparison.Ordinal);
        Assert.IsFalse(steps[open].Contains("$FUZZ_DIR/store", StringComparison.Ordinal), "the step that opens the reports never names the store of findings");
    }

    [TestMethod]
    public void PptxFuzzJob_ElevatesOnlyIssuesWrite_ForItself_AndExplainsIt()
    {
        string workflow = Workflow;
        string job = Job(workflow);

        StringAssert.Contains(job, "    permissions:\n      contents: read\n      issues: write\n", StringComparison.Ordinal);
        StringAssert.Contains(job, "# `issues: write` is for the public issues", StringComparison.Ordinal);
        StringAssert.Contains(workflow, "\npermissions:\n  contents: read\n\n", StringComparison.Ordinal);
    }

    [TestMethod]
    public void PptxFuzzJob_UploadingTheStoreOfFindings_WouldFailTheLint()
    {
        string job = Job(Workflow);
        string tampered = Workflow.Replace(job, job.Replace("${{ env.FUZZ_DIR }}/report/campaign.json", "fuzz/findings/**", StringComparison.Ordinal), StringComparison.Ordinal);

        string[] findings = [.. WorkflowLint.CheckText(WorkflowPath, tampered).Select(static finding => finding.ToString())];

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], "WF032", StringComparison.Ordinal);
    }
}
