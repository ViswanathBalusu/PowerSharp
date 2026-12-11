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

    private static readonly string[] s_reportFiles = ["${{ env.FUZZ_DIR }}/report/campaign.json", "${{ env.FUZZ_DIR }}/report/campaign.md"];

    private static string Workflow => File.ReadAllText(RepoPaths.Combine(".github", "workflows", "fuzz-nightly.yml"));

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
    public void FuzzNightly_UsesNoSecrets_AndUploadsOnlyTheReportFiles()
    {
        string workflow = Workflow;

        Assert.IsFalse(workflow.Contains("${{ secrets", StringComparison.Ordinal));
        Assert.IsFalse(workflow.Contains("${{ github.token", StringComparison.Ordinal));
        int upload = workflow.IndexOf("uses: actions/upload-artifact@", StringComparison.Ordinal);
        Assert.IsTrue(upload > 0);
        string[] paths = [.. workflow[upload..].Split('\n').Where(static line => line.Contains("/report/", StringComparison.Ordinal)).Select(static line => line.Trim())];
        CollectionAssert.AreEqual(s_reportFiles, paths);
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
