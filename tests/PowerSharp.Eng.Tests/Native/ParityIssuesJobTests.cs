// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Native;

/// <summary>T26.13.04: a failing nightly comparison of the rasterizers opens issues from the template, in a job that alone may write them.</summary>
[TestClass]
public sealed class ParityIssuesJobTests
{
    private static string Workflow => File.ReadAllText(RepoPaths.Combine(".github", "workflows", "native.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

    [TestMethod]
    public void TheJob_RunsAfterAFailingNightlyComparisonOnly()
    {
        string job = Job("parity-issues");

        StringAssert.Contains(job, "needs: parity\n", StringComparison.Ordinal);
        StringAssert.Contains(job, "if: ${{ failure() && github.event_name == 'schedule' }}", StringComparison.Ordinal);
        StringAssert.Contains(job, "issues: write", StringComparison.Ordinal);
        Assert.DoesNotContain("issues: write", Job("parity"), "the job that runs the code of the repository writes no issues");
        Assert.IsEmpty(WorkflowLint.CheckText(".github/workflows/native.yml", Workflow));
    }

    [TestMethod]
    public void TheJob_FillsTheTemplateWithTheEntryOfTheReport()
    {
        string job = Job("parity-issues");
        string template = File.ReadAllText(RepoPaths.Combine(".github", "ISSUE_TEMPLATE", "native-parity.md")).Replace("\r\n", "\n", StringComparison.Ordinal);

        StringAssert.Contains(job, "--rawfile template .github/ISSUE_TEMPLATE/native-parity.md", StringComparison.Ordinal);
        StringAssert.Contains(job, "parity-report.json", StringComparison.Ordinal);

        // What the job looks for in the template.
        StringAssert.Contains(template, "```json\n\n```", StringComparison.Ordinal);
        StringAssert.Contains(template, "<!-- link to the workflow run -->", StringComparison.Ordinal);
        StringAssert.Contains(template, "title: \"[Native parity]: \"", StringComparison.Ordinal);
    }

    private static string Job(string name)
    {
        Match job = Regex.Match(Workflow, $"(?ms)^  {name}:\n.*?(?=^  \\S|\\z)", RegexOptions.None, TimeSpan.FromSeconds(1));
        Assert.IsTrue(job.Success, name);
        return job.Value;
    }
}
