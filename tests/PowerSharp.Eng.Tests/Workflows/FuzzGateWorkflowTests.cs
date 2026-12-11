// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T36.23.04 and FR-TST-243: the reusable <c>_fuzz-gate</c> workflow that the release workflow calls passes the workflow lint and has the
/// shape the gate needs: it is called with a version, reads the statistics of the nightly campaigns and the open reports, holds the secret
/// only in the step that lists the advisories, and uploads nothing.
/// </summary>
[TestClass]
public sealed class FuzzGateWorkflowTests
{
    private const string WorkflowPath = ".github/workflows/_fuzz-gate.yml";

    private static readonly string[] s_stepsWithTheSecret = ["List the open reports"];

    private static string Workflow => File.ReadAllText(RepoPaths.Combine(".github", "workflows", "_fuzz-gate.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string[] Steps(string workflow)
    {
        return [.. workflow.Split("\n      - name: ").Skip(1).Select(static part => "- name: " + part)];
    }

    private static string StepName(string step)
    {
        int start = "- name: ".Length;
        return step[start..step.IndexOf('\n', StringComparison.Ordinal)];
    }

    [TestMethod]
    public void FuzzGate_PassesTheWorkflowLint()
    {
        string[] findings = [.. WorkflowLint.CheckText(WorkflowPath, Workflow).Select(static finding => finding.ToString())];

        CollectionAssert.AreEqual(Array.Empty<string>(), findings);
    }

    [TestMethod]
    public void FuzzGate_IsCalledWithAVersion_AndHasNoOtherTrigger()
    {
        string workflow = Workflow;

        StringAssert.Contains(workflow, "workflow_call:", StringComparison.Ordinal);
        StringAssert.Contains(workflow, "version:\n        description:", StringComparison.Ordinal);
        StringAssert.Contains(workflow, "required: true", StringComparison.Ordinal);
        Assert.IsFalse(workflow.Contains("schedule:", StringComparison.Ordinal) || workflow.Contains("push:", StringComparison.Ordinal) || workflow.Contains("pull_request", StringComparison.Ordinal));
    }

    [TestMethod]
    public void FuzzGate_ReadsTheStatisticsAndTheReports_ThenRunsTheGateLast()
    {
        string[] names = [.. Steps(Workflow).Select(StepName)];

        int statistics = Array.IndexOf(names, "Download the campaign statistics");
        int reports = Array.IndexOf(names, "List the open reports");
        int gate = Array.IndexOf(names, "Check the gate");
        Assert.IsTrue(statistics >= 0 && reports > statistics && gate > reports && gate == names.Length - 1, string.Join(", ", names));
        string step = Steps(Workflow)[gate];
        StringAssert.Contains(step, "gate --version \"$VERSION\" --statistics", StringComparison.Ordinal);
        StringAssert.Contains(step, "--open-public", StringComparison.Ordinal);
        StringAssert.Contains(step, "--open-security", StringComparison.Ordinal);
        StringAssert.Contains(step, "--enforce", StringComparison.Ordinal);
        StringAssert.Contains(Workflow, "--name fuzz-campaign-report", StringComparison.Ordinal);
        StringAssert.Contains(Workflow, "--workflow fuzz-nightly.yml", StringComparison.Ordinal);
    }

    [TestMethod]
    public void FuzzGate_TheSecretIsOnlyInTheStepThatListsTheAdvisories_AndItsAbsenceFailsTheStep()
    {
        string[] steps = Steps(Workflow);

        string[] withSecret = [.. steps.Where(static step => step.Contains("${{ secrets", StringComparison.Ordinal)).Select(StepName)];

        CollectionAssert.AreEqual(s_stepsWithTheSecret, withSecret);
        string list = steps.Single(static step => StepName(step) == "List the open reports");
        StringAssert.Contains(list, "if [ -z \"$ADVISORY_TOKEN\" ]", StringComparison.Ordinal);
        StringAssert.Contains(list, "exit 1", StringComparison.Ordinal);
    }

    [TestMethod]
    public void FuzzGate_JobHasReadOnlyScopes_AndUploadsNothing()
    {
        string workflow = Workflow;

        Assert.IsFalse(workflow.Contains(": write", StringComparison.Ordinal), "no scope is elevated");
        Assert.IsFalse(workflow.Contains("upload-artifact", StringComparison.Ordinal));
        Assert.IsFalse(workflow.Contains("actions/cache", StringComparison.Ordinal));
    }

    [TestMethod]
    public void FuzzGate_InputsReachTheShellAsEnvironmentVariables_NeverInTheScript()
    {
        string[] runBlocks = [.. Workflow.Split('\n').Where(static line => line.Contains("${{ inputs.", StringComparison.Ordinal))];

        Assert.IsTrue(runBlocks.All(static line => line.TrimStart().StartsWith("VERSION:", StringComparison.Ordinal) || line.TrimStart().StartsWith("ENFORCE:", StringComparison.Ordinal)), string.Join("\n", runBlocks));
    }
}
