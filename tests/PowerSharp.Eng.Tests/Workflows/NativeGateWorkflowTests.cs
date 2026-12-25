// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T26.14.07 and NFR-NFR-178: the reusable <c>_native-gate</c> workflow passes the workflow lint, and the jobs that it asks for are jobs of
/// the workflow that it names, so that renaming one of them does not go unnoticed until a release.
/// </summary>
[TestClass]
public sealed class NativeGateWorkflowTests
{
    private static string Read(string file)
    {
        return File.ReadAllText(RepoPaths.Combine(".github", "workflows", file)).Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("_native-gate.yml")]
    [DataRow("native.yml")]
    public void Workflow_PassesTheWorkflowLint(string file)
    {
        string[] findings = [.. WorkflowLint.CheckText(".github/workflows/" + file, Read(file)).Select(static finding => finding.ToString())];

        CollectionAssert.AreEqual(Array.Empty<string>(), findings);
    }

    [TestMethod]
    public void RequiredJobs_AreJobsOfTheirWorkflow()
    {
        string[] lines = [.. Read("_native-gate.yml").Split("REQUIRED: |\n")[1].Split('\n').TakeWhile(static line => line.StartsWith("        ", StringComparison.Ordinal)).Select(static line => line.Trim())];

        string[] fuzz = [.. lines.Where(static line => line.StartsWith("native.yml fuzz (", StringComparison.Ordinal))];
        Assert.HasCount(7, lines);
        Assert.HasCount(5, fuzz);
        foreach (string line in lines.Except(fuzz))
        {
            string[] parts = line.Split(' ', 2);
            StringAssert.Contains(Read(parts[0]), $"\n    name: {parts[1]}\n", StringComparison.Ordinal);
        }

        // A job of a matrix has the name of its target, and one that ran for less than an hour has more behind it.
        string workflow = Read("native.yml");
        StringAssert.Contains(workflow, "\n    name: fuzz (${{ matrix.target }})${{ github.event_name == 'workflow_dispatch' && inputs.fuzz_seconds < 3600 && ', short' || '' }}\n", StringComparison.Ordinal);
        foreach (string line in fuzz)
        {
            StringAssert.Contains(workflow, $"\n          - {line.Split('(', ')')[1]}\n", StringComparison.Ordinal);
        }
    }

    [TestMethod]
    [DataRow("test --sanitize address")]
    [DataRow("test --miri")]
    public void NativeWorkflow_RunsTheCheck(string command)
    {
        StringAssert.Contains(Read("native.yml"), "cargo xtask " + command + "\n", StringComparison.Ordinal);
    }
}
