// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T36.23.01 and FR-TST-240: the real <c>fuzz-nightly</c> workflow passes the workflow lint (including the rules that keep fuzz
/// findings private, WF030 to WF033) and has the shape the campaign needs: a nightly schedule, four hours by default, a restore
/// and a save of the evolved corpora that also runs after a failure, and an upload of the report files only.
/// </summary>
[TestClass]
public sealed class FuzzNightlyWorkflowTests
{
    private const string WorkflowPath = ".github/workflows/fuzz-nightly.yml";

    private static readonly string[] s_stepsWithAToken = ["List the reports that exist", "Open the reports"];

    private static readonly string[] s_stepsWithTheStore = ["Run the campaign"];

    private static readonly string[] s_reportFiles =
    [
        "${{ env.FUZZ_DIR }}/report/campaign.json",
        "${{ env.FUZZ_DIR }}/report/campaign.md",
        "${{ env.FUZZ_DIR }}/report/campaign-statistics.json",
        "${{ env.FUZZ_DIR }}/report/powersharp-fuzz.sarif",
    ];

    /// <summary>The commands of one subcommand of the script that opens the reports, which native.yml uses too.</summary>
    private static string ScriptPart(string name)
    {
        string script = File.ReadAllText(RepoPaths.Combine("eng", "ci", "fuzz-reports.sh"));
        int start = script.IndexOf($"\n  {name})\n", StringComparison.Ordinal);
        Assert.IsTrue(start > 0, name);
        return script[start..script.IndexOf("\n    ;;\n", start, StringComparison.Ordinal)];
    }

    private static string Workflow => File.ReadAllText(RepoPaths.Combine(".github", "workflows", "fuzz-nightly.yml"));

    // The steps of the job, each from its "- name:" line to the line before the next step (comments in between belong to the step above).
    private static string[] Steps(string workflow)
    {
        return [.. workflow.Replace("\r\n", "\n", StringComparison.Ordinal).Split("\n      - name: ").Skip(1).Select(static part => "- name: " + part)];
    }

    private static string StepName(string step)
    {
        int start = "- name: ".Length;
        return step[start..step.IndexOf('\n', StringComparison.Ordinal)];
    }

    [TestMethod]
    public void FuzzNightly_PassesTheWorkflowLint()
    {
        string[] findings = [.. WorkflowLint.CheckText(WorkflowPath, Workflow).Select(static finding => finding.ToString())];

        CollectionAssert.AreEqual(Array.Empty<string>(), findings);
    }

    [TestMethod]
    public void FuzzNightly_RunsNightlyAndOnRequest_WithFourHoursByDefault()
    {
        string workflow = Workflow;

        StringAssert.Contains(workflow, "schedule:", StringComparison.Ordinal);
        StringAssert.Contains(workflow, "- cron: \"30 21 * * *\"", StringComparison.Ordinal);
        StringAssert.Contains(workflow, "workflow_dispatch:", StringComparison.Ordinal);
        StringAssert.Contains(workflow, "HOURS: ${{ inputs.hours || '4' }}", StringComparison.Ordinal);
        StringAssert.Contains(workflow, "campaign --corpus", StringComparison.Ordinal);
        StringAssert.Contains(workflow, "--hours \"$HOURS\"", StringComparison.Ordinal);
    }

    [TestMethod]
    public void FuzzNightly_RunsOnTheDedicatedRunnerWhenTheVariableNamesIt()
    {
        StringAssert.Contains(Workflow, "runs-on: ${{ fromJSON(vars.FUZZ_RUNNER_LABELS || '\"ubuntu-latest\"') }}", StringComparison.Ordinal);
    }

    [TestMethod]
    public void FuzzNightly_RestoresAndSavesTheCorpora_AlsoAfterAFailure()
    {
        string[] lines = Workflow.Split('\n');

        int restore = Array.FindIndex(lines, static line => line.Contains("uses: actions/cache/restore@", StringComparison.Ordinal));
        int run = Array.FindIndex(lines, static line => line.Contains("- name: Run the campaign", StringComparison.Ordinal));
        int save = Array.FindIndex(lines, static line => line.Contains("uses: actions/cache/save@", StringComparison.Ordinal));

        Assert.IsTrue(restore >= 0 && run > restore && save > run, "restore, then the campaign, then save");
        StringAssert.Contains(lines[save - 1], "if: always()", StringComparison.Ordinal);
        StringAssert.Contains(lines[restore + 2], "${{ env.FUZZ_DIR }}/corpus", StringComparison.Ordinal);
        StringAssert.Contains(lines[save + 2], "${{ env.FUZZ_DIR }}/corpus", StringComparison.Ordinal);
    }

    [TestMethod]
    public void FuzzNightly_GivesNoTokenToTheCampaignOrThePlanningOrTheCache_AndUploadsOnlyTheReportFiles()
    {
        string workflow = Workflow;

        string[] withToken = [.. Steps(workflow).Where(static step => step.Contains("${{ secrets", StringComparison.Ordinal) || step.Contains("${{ github.token", StringComparison.Ordinal)).Select(StepName)];
        CollectionAssert.AreEqual(s_stepsWithAToken, withToken);
        int upload = workflow.IndexOf("uses: actions/upload-artifact@", StringComparison.Ordinal);
        Assert.IsTrue(upload > 0);
        string[] paths = [.. workflow[upload..].Split('\n').Where(static line => line.Contains("/report/", StringComparison.Ordinal)).Select(static line => line.Trim())];
        CollectionAssert.AreEqual(s_reportFiles, paths);
    }

    [TestMethod]
    public void FuzzNightly_RecordsTheStatistics_ForTheDashboard()
    {
        string workflow = Workflow;

        StringAssert.Contains(workflow, "--statistics \"$FUZZ_DIR/report/campaign-statistics.json\"", StringComparison.Ordinal);
        StringAssert.Contains(workflow, "--sarif \"$FUZZ_DIR/report/powersharp-fuzz.sarif\"", StringComparison.Ordinal);
    }

    [TestMethod]
    public void FuzzNightly_ReportsTheFindings_AfterTheCampaign_InThreeSteps_AlsoAfterAFailure()
    {
        string workflow = Workflow;
        string[] steps = Steps(workflow);
        string[] names = [.. steps.Select(StepName)];

        int run = Array.IndexOf(names, "Run the campaign");
        int list = Array.IndexOf(names, "List the reports that exist");
        int plan = Array.IndexOf(names, "Plan the reports");
        int open = Array.IndexOf(names, "Open the reports");
        int summarize = Array.IndexOf(names, "Summarize the campaign");

        Assert.IsTrue(run >= 0 && list > run && plan > list && open > plan && summarize > open, "campaign, list, plan, open, summary");
        StringAssert.Contains(steps[list], "if: always()", StringComparison.Ordinal);
        StringAssert.Contains(steps[plan], "if: always()", StringComparison.Ordinal);
        StringAssert.Contains(steps[open], "if: always()", StringComparison.Ordinal);
        StringAssert.Contains(steps[list], "run: bash eng/ci/fuzz-reports.sh list", StringComparison.Ordinal);
        StringAssert.Contains(steps[plan], "run: bash eng/ci/fuzz-reports.sh plan", StringComparison.Ordinal);
        StringAssert.Contains(steps[open], "run: bash eng/ci/fuzz-reports.sh open", StringComparison.Ordinal);
    }

    [TestMethod]
    public void TheReportScript_ReadsFindingsInThePlanOnly_AndUsesTokensInTheOtherTwoOnly()
    {
        string list = ScriptPart("list");
        string plan = ScriptPart("plan");
        string open = ScriptPart("open");

        StringAssert.Contains(plan, "report-findings --findings \"$FUZZ_DIR/store\" --out \"$FUZZ_DIR/issues\"", StringComparison.Ordinal);
        StringAssert.Contains(plan, "--known-$group", StringComparison.Ordinal);
        StringAssert.Contains(open, "gh issue create", StringComparison.Ordinal);
        StringAssert.Contains(open, "gh api --method POST \"repos/$GITHUB_REPOSITORY/security-advisories\"", StringComparison.Ordinal);
        Assert.IsFalse(plan.Contains("TOKEN", StringComparison.Ordinal));
        Assert.IsFalse(list.Contains("/store", StringComparison.Ordinal) || open.Contains("/store", StringComparison.Ordinal));
    }

    [TestMethod]
    public void FuzzNightly_JobPermissions_AreReadOnlyContentsAndIssuesWrite_ForTheJobOnly()
    {
        string workflow = Workflow;

        int top = workflow.IndexOf("\npermissions:\n  contents: read\n\n", StringComparison.Ordinal);
        int job = workflow.IndexOf("    permissions:\n      contents: read\n      issues: write\n", StringComparison.Ordinal);
        Assert.IsTrue(top > 0, "the top-level permissions stay contents: read");
        Assert.IsTrue(job > top, "the job adds issues: write");
        Assert.AreEqual(1, workflow.Split('\n').Count(static line => line.Trim() == "issues: write"), "only the job elevates a scope");
    }

    [TestMethod]
    public void FuzzNightly_OnlyTheCampaign_NamesTheStoreOfFindings()
    {
        // The reports are made by eng/ci/fuzz-reports.sh, whose part that opens them never names the store.
        string[] withStore = [.. Steps(Workflow).Where(static step => step.Contains("$FUZZ_DIR/store", StringComparison.Ordinal)).Select(StepName)];

        CollectionAssert.AreEqual(s_stepsWithTheStore, withStore);
    }

    [TestMethod]
    public void FuzzNightly_UploadingTheStoreOfFindings_WouldFailTheLint()
    {
        string tampered = Workflow.Replace("${{ env.FUZZ_DIR }}/report/campaign.json", "fuzz/findings/**", StringComparison.Ordinal);

        string[] findings = [.. WorkflowLint.CheckText(WorkflowPath, tampered).Select(static finding => finding.ToString())];

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], "WF032", StringComparison.Ordinal);
    }
}
