using System.Text.Json;
using PowerSharp.Coverage;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Coverage;

/// <summary>Tests of <c>powersharp-coverage gate</c> (T36.11.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CoverageGateCliTests
{
    private static string Fixture(params string[] parts)
    {
        return Path.Combine([AppContext.BaseDirectory, "Fixtures", "CoverageReports", .. parts]);
    }

    private static string Targets => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Coverage", "coverage-targets.json");

    private static (int Exit, string Output, string Error) Run(params string[] args)
    {
        using StringWriter output = new() { NewLine = "\n" };
        using StringWriter error = new() { NewLine = "\n" };
        int exit = CoverageCli.Run(args, output, error, AppContext.BaseDirectory);
        return (exit, output.ToString(), error.ToString());
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Gate_TargetsMissedBeforeEnforcement_ExitsWithZeroAndWarns()
    {
        (int exit, string output, string error) = Run("gate", "--coverage", Fixture("run"), "--targets", Targets, "--milestone", "M2");

        Assert.AreEqual(0, exit, error);
        StringAssert.Contains(output, "warning: PowerSharp.Text: lines coverage 80.00% is below the target 85.00%");
        StringAssert.Contains(output, "coverage gate: 4 assemblies, 0 errors, ");
        StringAssert.Contains(output, "targets reported only at M2");
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Gate_TargetsMissedFromTheEnforcementMilestone_ExitsWithOne()
    {
        (int exit, string output, _) = Run("gate", "--coverage", Fixture("run"), "--targets", Targets, "--milestone", "M7");

        Assert.AreEqual(1, exit);
        StringAssert.Contains(output, "error: PowerSharp.Text: lines coverage 80.00% is below the target 85.00%");
        StringAssert.Contains(output, "targets enforced at M7");
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Gate_MilestoneComesFromTheTargetsFileWhenNotGiven()
    {
        using TestTempDirectory temp = new();
        string targets = temp.WriteAllText("targets.json", """
            { "version": 1, "enforcedFrom": "M2", "currentMilestone": "M2",
              "targets": [ { "name": "t", "assemblies": ["PowerSharp.Text"], "lines": 85 } ] }
            """);

        (int exit, string output, _) = Run("gate", "--coverage", Fixture("run"), "--targets", targets);

        Assert.AreEqual(1, exit);
        StringAssert.Contains(output, "targets enforced at M2");
    }

    [TestMethod]
    [Requirement("FR-TST-442")]
    public void Gate_DropAgainstTheBase_ExitsWithOneUnlessTheDescriptionJustifiesIt()
    {
        using TestTempDirectory temp = new();
        string unjustified = temp.WriteAllText("pr1.md", "## Summary\n\nNothing about coverage here.\n");
        string justified = temp.WriteAllText("pr2.md", "## Summary\n\nCoverage-Justification: the legacy reader and its tests were removed\n");
        string[] common = ["gate", "--coverage", Fixture("run"), "--targets", Targets, "--milestone", "M0", "--base", Fixture("base")];

        (int withoutExit, string withoutOutput, _) = Run([.. common, "--pr-description", unjustified]);
        (int withExit, string withOutput, string withError) = Run([.. common, "--pr-description", justified]);

        Assert.AreEqual(1, withoutExit);
        StringAssert.Contains(withoutOutput, "error: PowerSharp.Text: line coverage fell from 81.00% to 80.00%");
        Assert.AreEqual(0, withExit, withError);
        Assert.IsFalse(withOutput.Contains("error:", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-TST-442")]
    public void Gate_ChangedFiles_RestrictTheComparisonToTheTouchedAssemblies()
    {
        using TestTempDirectory temp = new();
        string changed = temp.WriteAllText("changed.txt", "M\tsrc/PowerSharp.Primitives/Options/A.cs\nM\tdocs/readme.md\n");

        (int exit, _, string error) = Run("gate", "--coverage", Fixture("run"), "--targets", Targets, "--milestone", "M0", "--base", Fixture("base"), "--changed", changed);

        Assert.AreEqual(0, exit, "Text and Export.Pdf dropped, but this pull request touches only Primitives. " + error);
    }

    [TestMethod]
    [Requirement("FR-TST-440")]
    public void Gate_WritesMarkdownAndJson()
    {
        using TestTempDirectory temp = new();

        (int exit, string output, string error) = Run(
            "gate",
            "--coverage",
            Fixture("run"),
            "--targets",
            Targets,
            "--milestone",
            "M2",
            "--markdown",
            temp.GetPath("out", "gate.md"),
            "--json",
            temp.GetPath("out", "gate.json"));

        Assert.AreEqual(0, exit, error);
        StringAssert.Contains(output, "coverage gate: wrote ");
        StringAssert.Contains(File.ReadAllText(temp.GetPath("out", "gate.md")), "## Coverage gate");
        using var json = JsonDocument.Parse(File.ReadAllText(temp.GetPath("out", "gate.json")));
        Assert.IsTrue(json.RootElement.GetProperty("passed").GetBoolean());
    }

    [TestMethod]
    public void Gate_UsageErrors_ExitWithTwo()
    {
        using TestTempDirectory temp = new();
        string run = Fixture("run");

        Assert.AreEqual(2, Run("gate").Exit, "no --coverage");
        Assert.AreEqual(2, Run("gate", "--coverage").Exit, "option without a value");
        Assert.AreEqual(2, Run("gate", "--coverage", run, "--targets", Targets, "--bogus", "x").Exit, "unknown option");
        Assert.AreEqual(2, Run("gate", "--coverage", run, "--targets", Targets, "--milestone", "soon").Exit, "bad milestone");
        Assert.AreEqual(2, Run("gate", "--coverage", run, "--targets", temp.GetPath("missing.json")).Exit, "missing targets");
        Assert.AreEqual(2, Run("gate", "--coverage", temp.GetPath("missing"), "--targets", Targets).Exit, "missing coverage path");
        Assert.AreEqual(2, Run("gate", "--coverage", run, "--targets", Targets, "--changed", temp.GetPath("missing.txt")).Exit, "missing changed-files list");
        Assert.AreEqual(2, Run("gate", "--coverage", run, "--targets", Targets, "--pr-description", temp.GetPath("missing.md")).Exit, "missing description");
    }

    [TestMethod]
    public void Gate_DefaultTargetsPath_IsResolvedAgainstTheWorkingDirectory()
    {
        using TestTempDirectory temp = new();
        File.Copy(Targets, temp.GetPath("coverage-targets.json"));
        Directory.CreateDirectory(temp.GetPath("eng"));
        File.Copy(Targets, temp.GetPath("eng", "coverage-targets.json"));
        using StringWriter output = new() { NewLine = "\n" };
        using StringWriter error = new() { NewLine = "\n" };

        int exit = CoverageCli.Run(["gate", "--coverage", Fixture("run"), "--milestone", "M0"], output, error, temp.Path);

        Assert.AreEqual(0, exit, error.ToString());
    }
}
