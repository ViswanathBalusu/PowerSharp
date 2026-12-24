// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T14.27.04, TR-IMG-017 and FR-IMG-704: the <c>fuzz-imaging</c> job of the real <c>nightly</c> workflow runs every imaging target for an hour, keeps a corpus per
/// target, reports findings without their input and measures the cancellation. Its targets are compared with the registry by the tests of the fuzzer.
/// </summary>
[TestClass]
public sealed class NightlyImagingFuzzJobTests
{
    private static readonly string[] s_stepsWithToken = ["List the reports that exist", "Open the reports"];

    private static string Workflow => File.ReadAllText(RepoPaths.Combine(".github", "workflows", "nightly.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Job
    {
        get
        {
            string[] lines = Workflow.Split('\n');
            int start = Array.IndexOf(lines, "  fuzz-imaging:");
            Assert.IsGreaterThanOrEqualTo(0, start, "the job fuzz-imaging exists");
            int end = Array.FindIndex(lines, start + 1, static line => Regex.IsMatch(line, "^  \\S", RegexOptions.None, TimeSpan.FromSeconds(1)));
            return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
        }
    }

    [TestMethod]
    public void ImagingFuzzJob_RunsEachTargetForAnHour_AndMinimizesTheFindings()
    {
        string job = Job;

        StringAssert.Contains(Workflow, "\n    - cron: ", StringComparison.Ordinal);
        StringAssert.Contains(job, "FUZZ_MINUTES: ${{ inputs.fuzz-minutes || '60' }}", StringComparison.Ordinal);
        StringAssert.Contains(job, "campaign --target \"$TARGET\"", StringComparison.Ordinal);
        StringAssert.Contains(job, "--seconds $((FUZZ_MINUTES * 60))", StringComparison.Ordinal);
        StringAssert.Contains(job, "fail-fast: false", StringComparison.Ordinal);
        Assert.DoesNotContain("--no-minimize", job);
    }

    [TestMethod]
    public void ImagingFuzzJob_KeepsACorpusPerTarget_WhoseKeyIsNotTheStartOfAnother()
    {
        string[] keys = [.. Job.Split('\n').Select(static line => line.Trim()).Where(static line => line.Contains("imaging-fuzz-corpus-", StringComparison.Ordinal))];

        // The key and the prefix of the restore, and the key of the save.
        Assert.HasCount(3, keys);
        Assert.IsTrue(keys.All(static key => key.Contains("imaging-fuzz-corpus-${{ matrix.target }}_", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ImagingFuzzJob_CancelsTheSlowestInputsWithinOneHundredMilliseconds_AlsoAfterAFinding()
    {
        string[] steps = Job.Split("\n      - name: ");
        int campaign = Array.FindIndex(steps, static step => step.StartsWith("Run the campaign\n", StringComparison.Ordinal));
        int cancel = Array.FindIndex(steps, static step => step.StartsWith("Cancel the slowest inputs\n", StringComparison.Ordinal));

        Assert.IsTrue(campaign > 0 && cancel > campaign, "the campaign, then the cancellation");
        StringAssert.Contains(steps[cancel], "cancel --target \"$TARGET\" --corpus \"$FUZZ_DIR/corpus\" --milliseconds 100", StringComparison.Ordinal);
        StringAssert.Contains(steps[cancel], "if: ${{ !cancelled() }}", StringComparison.Ordinal);
        StringAssert.Contains(steps[cancel], "timeout-minutes:", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ImagingFuzzJob_GivesATokenOnlyToTheStepsThatCallGh_AndPassesTheLint()
    {
        string[] withToken =
        [
            .. Job.Split("\n      - name: ").Where(static step => step.Contains("${{ secrets", StringComparison.Ordinal) || step.Contains("${{ github.token", StringComparison.Ordinal))
                .Select(static step => step[..step.IndexOf('\n', StringComparison.Ordinal)]),
        ];

        CollectionAssert.AreEqual(s_stepsWithToken, withToken);
        Assert.IsEmpty(WorkflowLint.CheckText(".github/workflows/nightly.yml", Workflow));
    }

    [TestMethod]
    public void ImagingFuzzJob_UploadingTheStoreOfFindings_WouldFailTheLint()
    {
        string tampered = Workflow.Replace(Job, Job.Replace("${{ env.FUZZ_DIR }}/report/campaign.json", "fuzz/findings/**", StringComparison.Ordinal), StringComparison.Ordinal);

        string[] findings = [.. WorkflowLint.CheckText(".github/workflows/nightly.yml", tampered).Select(static finding => finding.ToString())];

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], "WF032", StringComparison.Ordinal);
    }
}
