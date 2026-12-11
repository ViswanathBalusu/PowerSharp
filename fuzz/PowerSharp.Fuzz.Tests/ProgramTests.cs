// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the command line of T36.06.02 (<c>list</c>, <c>smoke</c>, <c>run</c>; FR-TST-218).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ProgramTests
{
    private static (int ExitCode, string Output, string Error) Invoke(TargetRegistry registry, params string[] args)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        int exitCode = Program.Run(args, output, error, registry);
        return (exitCode, output.ToString(), error.ToString());
    }

    [TestMethod]
    public void Help_PrintsUsage()
    {
        (int exitCode, string output, _) = Invoke(TargetRegistry.CreateDefault(), "help");

        Assert.AreEqual(Program.Success, exitCode);
        Assert.Contains("smoke", output);
    }

    [TestMethod]
    public void NoArguments_IsAUsageError()
    {
        (int exitCode, _, string error) = Invoke(TargetRegistry.CreateDefault());

        Assert.AreEqual(Program.UsageError, exitCode);
        Assert.Contains("Usage:", error);
    }

    [TestMethod]
    public void List_PrintsEveryTargetWithItsFormat()
    {
        (int exitCode, string output, _) = Invoke(TargetRegistry.CreateDefault(), "list");

        Assert.AreEqual(Program.Success, exitCode);
        Assert.Contains("markdown\tText\n", output);
        Assert.Contains("safe-xml\tXml\n", output);
        Assert.HasCount(TargetRegistry.CreateDefault().Targets.Count, output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [TestMethod]
    [DataRow("frobnicate")]
    [DataRow("smoke", "--target", "no-such-target")]
    [DataRow("smoke", "--inputs", "0")]
    [DataRow("smoke", "--inputs", "-5")]
    [DataRow("smoke", "--seconds", "abc")]
    [DataRow("smoke", "--seed")]
    [DataRow("smoke", "--colour", "red")]
    [DataRow("smoke", "markdown")]
    [DataRow("run")]
    [DataRow("run", "--target", "markdown")]
    [DataRow("list", "extra")]
    public void BadArguments_AreUsageErrors(params string[] args)
    {
        (int exitCode, _, string error) = Invoke(TargetRegistry.CreateDefault(), args);

        Assert.AreEqual(Program.UsageError, exitCode);
        Assert.StartsWith("PowerSharp.Fuzz: ", error);
    }

    [TestMethod]
    [Requirement("FR-TST-218")]
    public void Smoke_SelectedTarget_RunsTheInputLimit()
    {
        (int exitCode, string output, string error) = Invoke(TargetRegistry.CreateDefault(), "smoke", "--target", "guide-formula", "--inputs", "300", "--seed", "7");

        Assert.AreEqual(Program.Success, exitCode, error + output);
        Assert.StartsWith("guide-formula: 300 inputs, ", output);
        Assert.Contains("stopped at the input limit", output);
        Assert.Contains("(seed 7)", output);
    }

    [TestMethod]
    public void Run_NamedTarget_RunsIt()
    {
        (int exitCode, string output, string error) = Invoke(TargetRegistry.CreateDefault(), "run", "motion-path", "--inputs", "100", "--seconds", "30");

        Assert.AreEqual(Program.Success, exitCode, error + output);
        Assert.StartsWith("motion-path: 100 inputs, ", output);
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Smoke_Finding_ExitsWithOneAndWritesTheFindingFolder()
    {
        using var temp = new TestTempDirectory();
        TargetRegistry registry = new TargetRegistry().Register(new PlantedBugTarget()).Register(new RecordingTarget("recording", "abc"));

        (int exitCode, string output, _) = Invoke(registry, "smoke", "--inputs", "2000", "--findings", temp.Path);

        Assert.AreEqual(Program.FindingsFound, exitCode, output);
        Assert.Contains("planted-bug: 2000 inputs, ", output);
        Assert.Contains("recording: 2000 inputs, ", output);
        Assert.Contains("  UnexpectedException ", output);
        string[] folders = Directory.GetDirectories(Path.Combine(temp.Path, "planted-bug"));
        Assert.HasCount(1, folders);
        Assert.IsTrue(File.Exists(Path.Combine(folders[0], FindingLayout.InputFileName)));
        Assert.IsTrue(File.Exists(Path.Combine(folders[0], FindingLayout.StackFileName)));
        var metadata = FindingMetadata.Parse(File.ReadAllText(Path.Combine(folders[0], FindingLayout.MetadataFileName)));
        Assert.AreEqual("planted-bug", metadata.Target);
        Assert.AreEqual(Program.DefaultSeed, metadata.Seed);
        Assert.AreEqual(Engine.EngineName, metadata.Engine);
    }
}
