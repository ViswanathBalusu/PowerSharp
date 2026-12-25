// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Eng.Build;
using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T39.17.05 and T39.18.03: the conformance suite of the MCP server and the red-team suite run on every pull request and every night. The test step runs the
/// whole solution, one part in each leg of its matrix, so this holds as long as the projects are in it, every part has a leg (and every project a part,
/// <c>TestPartsTests</c>), no filter keeps a pull request out, and the step can fail the job.
/// </summary>
[TestClass]
public sealed class SuiteWiringTests
{
    private const string Test = "bash eng/ci/annotate.sh dotnet run tools/Build/Build.cs -- test --ci";

    [TestMethod]
    [DataRow("PowerSharp.Mcp.Conformance")]
    [DataRow("PowerSharp.Ai.RedTeam")]
    public void Suite_IsInTheSolution_AndIsATestProject(string project)
    {
        string path = "tests/" + project + "/" + project + ".csproj";
        var solution = XDocument.Load(RepoPaths.Combine("PowerSharp.slnx"));
        Assert.ContainsSingle(solution.Descendants("Project").Where(item => (string?)item.Attribute("Path") == path));
        var file = XDocument.Load(RepoPaths.Combine("tests", project, project + ".csproj"));
        Assert.AreEqual("MSTest.Sdk", (string?)file.Root!.Attribute("Sdk"));
        Assert.IsEmpty(file.Descendants("IsTestApplication"));
    }

    [TestMethod]
    public void PullRequests_RunTheWholeSolution_WhateverTheyTouch()
    {
        string workflow = Read("ci.yml");
        string triggers = Section(workflow, "on:");
        Assert.Contains("  pull_request:", triggers);
        Assert.DoesNotMatchRegex(new Regex("^ +(paths|paths-ignore):", RegexOptions.Multiline, TimeSpan.FromSeconds(1)), triggers);
        AssertRuns(workflow);
        Assert.IsEmpty(WorkflowLint.CheckText(".github/workflows/ci.yml", workflow).Select(static finding => finding.ToString()).ToArray());
    }

    [TestMethod]
    public void Nights_RunTheWholeSolution()
    {
        string workflow = Read("nightly.yml");
        Assert.Contains("  schedule:", Section(workflow, "on:"));
        AssertRuns(workflow);
    }

    // The step is there, has no condition and does not hide a failure.
    private static void AssertRuns(string workflow)
    {
        string step = workflow.Split("\n      - ").First(static part => part.Contains("run: " + Test, StringComparison.Ordinal));
        Assert.StartsWith("name: Test\n", step);
        Assert.DoesNotContain("\n        if:", step);
        Assert.DoesNotContain("continue-on-error", step);
        Assert.DoesNotContain("--filter", step);
        Assert.Contains("PART: ${{ matrix.part }}", step);
        Assert.Contains(" --part \"$PART\"\n", step + "\n");
        string job = workflow[..workflow.IndexOf(step, StringComparison.Ordinal)];
        string matrix = job[job.LastIndexOf("      matrix:\n", StringComparison.Ordinal)..];
        Assert.Contains("\n        part: [" + string.Join(", ", BuildPlan.TestParts) + "]\n", matrix);
        Assert.DoesNotContain("exclude:", matrix);
    }

    private static string Read(string name)
    {
        return File.ReadAllText(RepoPaths.Combine(".github", "workflows", name)).ReplaceLineEndings("\n");
    }

    // From the key to the next line without indentation.
    private static string Section(string workflow, string key)
    {
        string[] lines = workflow.Split('\n');
        int start = Array.IndexOf(lines, key);
        Assert.IsGreaterThanOrEqualTo(0, start, key);
        int end = Array.FindIndex(lines, start + 1, static line => line.Length > 0 && !char.IsWhiteSpace(line[0]) && line[0] != '#');
        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
    }
}
