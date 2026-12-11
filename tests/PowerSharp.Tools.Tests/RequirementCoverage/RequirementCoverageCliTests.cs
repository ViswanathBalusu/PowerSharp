using System.Text.Json;
using PowerSharp.Coverage;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.RequirementCoverage;

/// <summary>Tests of <c>powersharp-coverage requirements</c> (T36.11.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RequirementCoverageCliTests
{
    private static (int Exit, string Output, string Error) Run(string workingDirectory, params string[] args)
    {
        using StringWriter output = new() { NewLine = "\n" };
        using StringWriter error = new() { NewLine = "\n" };
        int exit = CoverageCli.Run(args, output, error, workingDirectory);
        return (exit, output.ToString(), error.ToString());
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void Requirements_FixtureRepository_WritesMarkdownAndJsonAndSucceeds()
    {
        using RequirementFixture fixture = new();

        (int exit, string output, string error) = Run(
            fixture.Root,
            "requirements",
            "--tests",
            fixture.TestsDirectory,
            "--pattern",
            "Fixture.Tests.dll",
            "--markdown",
            fixture.GetPath("out", "requirements.md"),
            "--json",
            fixture.GetPath("out", "requirements.json"));

        Assert.AreEqual(0, exit, error);
        StringAssert.Contains(output, "requirements: 3 of 7 have tests, 2 P0 without tests, 1 unknown IDs (5 of 5 tests in 1 assemblies name a requirement)");
        StringAssert.Contains(File.ReadAllText(fixture.GetPath("out", "requirements.md")), "### P0 requirements without tests");
        using var json = JsonDocument.Parse(File.ReadAllText(fixture.GetPath("out", "requirements.json")));
        Assert.AreEqual(7, json.RootElement.GetProperty("requirements").GetArrayLength());
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void Requirements_RootFoundUpwardsFromTheWorkingDirectory()
    {
        using RequirementFixture fixture = new();

        (int exit, string output, string error) = Run(fixture.GetPath("tests"), "requirements", "--tests", ".", "--pattern", "Fixture.Tests.dll");

        Assert.AreEqual(0, exit, error);
        StringAssert.Contains(output, "3 of 7 have tests");
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void Requirements_TwoBuildsOfTheSameAssembly_AreScannedOnce()
    {
        using RequirementFixture fixture = new();
        _ = FixtureAssembly.Write(fixture.GetPath("tests", "Fixture.Tests", "bin", "InvariantGlobalizationOff"));

        (int exit, string output, _) = Run(fixture.Root, "requirements", "--tests", fixture.TestsDirectory, "--pattern", "Fixture.Tests.dll");

        Assert.AreEqual(0, exit);
        StringAssert.Contains(output, "(5 of 5 tests in 1 assemblies name a requirement)");
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void Requirements_DueByRestrictsTheP0Gaps()
    {
        using RequirementFixture fixture = new();

        (int exit, string output, _) = Run(fixture.Root, "requirements", "--tests", fixture.TestsDirectory, "--pattern", "Fixture.Tests.dll", "--due-by", "M2");

        Assert.AreEqual(0, exit);
        StringAssert.Contains(output, "1 P0 without tests");
    }

    [TestMethod]
    [Requirement("FR-TST-012")]
    public void Requirements_FailOnUnknown_ExitsWithOneAndNamesTheId()
    {
        using RequirementFixture fixture = new();

        (int exit, _, string error) = Run(fixture.Root, "requirements", "--tests", fixture.TestsDirectory, "--pattern", "Fixture.Tests.dll", "--fail-on-unknown");

        Assert.AreEqual(1, exit);
        StringAssert.Contains(error, "FR-ZZZ-999 is not defined in the spec (named by Fixture.Tests.AlphaTests.Test2)");
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void Requirements_FailOnP0Gaps_ExitsWithOneUnlessNoneAreDue()
    {
        using RequirementFixture fixture = new();
        string[] common = ["requirements", "--tests", fixture.TestsDirectory, "--pattern", "Fixture.Tests.dll", "--fail-on-p0-gaps"];

        (int exit, _, string error) = Run(fixture.Root, common);
        (int dueExit, _, _) = Run(fixture.Root, [.. common, "--due-by", "M1"]);

        Assert.AreEqual(1, exit);
        StringAssert.Contains(error, "2 P0 requirements have no test, the first is FR-AAA-002");
        Assert.AreEqual(0, dueExit);
    }

    [TestMethod]
    public void Requirements_UsageErrors_ExitWithTwo()
    {
        using RequirementFixture fixture = new();
        using TestTempDirectory empty = new();

        Assert.AreEqual(2, Run(fixture.Root, "requirements").Exit, "no --tests");
        Assert.AreEqual(2, Run(fixture.Root, "requirements", "--tests").Exit, "option without a value");
        Assert.AreEqual(2, Run(fixture.Root, "requirements", "--tests", fixture.TestsDirectory, "--bogus", "x").Exit, "unknown option");
        Assert.AreEqual(2, Run(fixture.Root, "requirements", "--tests", fixture.TestsDirectory, "--due-by", "soon").Exit, "bad milestone");
        Assert.AreEqual(2, Run(fixture.Root, "requirements", "--tests", fixture.TestsDirectory, "--max-listed", "many").Exit, "bad number");
        Assert.AreEqual(2, Run(fixture.Root, "requirements", "--tests", fixture.GetPath("missing")).Exit, "missing path");
        Assert.AreEqual(2, Run(fixture.Root, "requirements", "--tests", empty.Path).Exit, "no assembly in the directory");
        Assert.AreEqual(2, Run(empty.Path, "requirements", "--tests", fixture.TestsDirectory).Exit, "no repository above the working directory");
    }

    [TestMethod]
    public void Help_PrintsTheUsageAndSucceeds_AndUnknownCommandFails()
    {
        using TestTempDirectory temp = new();

        (int exit, string output, _) = Run(temp.Path, "help");
        (int none, _, string noneError) = Run(temp.Path);
        (int unknown, _, string unknownError) = Run(temp.Path, "frobnicate");

        Assert.AreEqual(0, exit);
        StringAssert.Contains(output, "requirements");
        StringAssert.Contains(output, "gate");
        Assert.AreEqual(2, none);
        StringAssert.Contains(noneError, "Usage: powersharp-coverage");
        Assert.AreEqual(2, unknown);
        StringAssert.Contains(unknownError, "unknown command 'frobnicate'");
    }
}
