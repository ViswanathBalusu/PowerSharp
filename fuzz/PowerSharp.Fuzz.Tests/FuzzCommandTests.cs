// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Regressions;
using PowerSharp.Fuzz.Seeds;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the commands of T36.06.08: <c>regress</c>, <c>promote</c> (FR-TST-215), <c>seeds</c> and the <c>--seeds</c> option (FR-TST-216).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FuzzCommandTests
{
    private static (int ExitCode, string Output, string Error) Invoke(TargetRegistry registry, params string[] args)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        int exitCode = Program.Run(args, output, error, registry);
        return (exitCode, output.ToString(), error.ToString());
    }

    private static TargetRegistry Planted()
    {
        return new TargetRegistry().Register(new PlantedBugTarget());
    }

    private static TargetRegistry Fixed()
    {
        return new TargetRegistry().Register(new FixedBugTarget());
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void Regress_PassingInputs_ExitsWithZero()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText("planted-bug/ok.bin", "hello");

        (int exitCode, string output, string error) = Invoke(Planted(), "regress", "--dir", temp.Path);

        Assert.AreEqual(Program.Success, exitCode, error + output);
        Assert.StartsWith("1 regression inputs run, 0 failed, 0 problems (", output);
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void Regress_FailingInputAndProblems_ExitWithOneAndNameThem()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText("planted-bug/back.bin", "BUG");
        _ = temp.WriteAllText("planted-bug/typo.dta", "x");

        (int exitCode, string output, _) = Invoke(Planted(), "regress", "--dir", temp.Path);

        Assert.AreEqual(Program.FindingsFound, exitCode);
        Assert.Contains("1 regression inputs run, 1 failed, 1 problems", output);
        Assert.Contains("failed: planted-bug/back: UnexpectedException ", output);
        Assert.Contains("problem: planted-bug/typo.dta: ", output);
    }

    [TestMethod]
    public void Regress_TargetOption_RunsOnlyThatTarget()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText("planted-bug/back.bin", "BUG");
        _ = temp.WriteAllText("recording/x.bin", "abc");
        TargetRegistry registry = Planted().Register(new RecordingTarget("recording"));

        (int exitCode, string output, _) = Invoke(registry, "regress", "--dir", temp.Path, "--target", "recording");

        Assert.AreEqual(Program.Success, exitCode, output);
        Assert.StartsWith("1 regression inputs run, 0 failed, 0 problems", output);
    }

    // It runs every regression input of the repository, and the first one of a target compiles its parser. That took 6 seconds without coverage.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Regress_WithoutDir_UsesTheRepositoryFolder()
    {
        (int exitCode, string output, string error) = Invoke(TargetRegistry.CreateDefault(), "regress");

        Assert.AreEqual(Program.Success, exitCode, error + output);
        Assert.Contains("regression inputs run, 0 failed, 0 problems", output);
    }

    [TestMethod]
    [DataRow("regress", "--target", "no-such-target")]
    [DataRow("regress", "--bogus")]
    [DataRow("regress", "extra")]
    [DataRow("regress", "--dir")]
    [DataRow("regress", "--dir", "no-such-regression-folder-for-the-test")]
    [DataRow("promote")]
    [DataRow("promote", "no-such-findings-folder-for-the-test")]
    [DataRow("promote", "a", "b")]
    [DataRow("promote", "--dir")]
    [DataRow("promote", "--colour", "red")]
    [DataRow("seeds")]
    [DataRow("seeds", "no-such-target", "--from", "x")]
    [DataRow("seeds", "markdown")]
    [DataRow("seeds", "markdown", "--from", "no-such-source-for-the-test", "--out", "x")]
    [DataRow("seeds", "markdown", "--zip", "no-such-zip-for-the-test", "--out", "x")]
    [DataRow("seeds", "markdown", "--from", "x", "--max-seeds", "0")]
    [DataRow("seeds", "markdown", "--from", "x", "--budget", "abc")]
    [DataRow("seeds", "markdown", "--from", "x", "--colour", "red")]
    [DataRow("seeds", "markdown", "extra", "--from", "x")]
    [DataRow("smoke", "--seeds", "no-such-seed-folder-for-the-test")]
    public void BadArguments_AreUsageErrors(params string[] args)
    {
        (int exitCode, _, string error) = Invoke(TargetRegistry.CreateDefault(), args);

        Assert.AreEqual(Program.UsageError, exitCode);
        Assert.StartsWith("PowerSharp.Fuzz: ", error);
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void Promote_FixedFinding_BecomesARegressionInputThatTheRegressCommandRuns()
    {
        using var findings = new TestTempDirectory();
        using var regressions = new TestTempDirectory();
        _ = Invoke(Planted(), "smoke", "--inputs", "2000", "--findings", findings.Path, "--minimize");

        // The bug is not fixed yet: nothing is added.
        (int stillFailing, string refused, _) = Invoke(Planted(), "promote", findings.Path, "--dir", regressions.Path);
        Assert.AreEqual(Program.FindingsFound, stillFailing, refused);
        Assert.Contains("still fails (UnexpectedException); not added", refused);
        Assert.Contains("0 regression inputs added, 1 findings still fail.", refused);
        Assert.IsFalse(Directory.Exists(Path.Combine(regressions.Path, "planted-bug")));

        // After the fix it is.
        (int added, string output, string error) = Invoke(Fixed(), "promote", findings.Path, "--dir", regressions.Path);
        Assert.AreEqual(Program.Success, added, error + output);
        Assert.Contains("1 regression inputs added, 0 findings still fail.", output);
        string[] inputs = Directory.GetFiles(Path.Combine(regressions.Path, "planted-bug"), "*.bin");
        Assert.HasCount(1, inputs);
        CollectionAssert.AreEqual("BUG"u8.ToArray(), File.ReadAllBytes(inputs[0]));

        (int again, string second, _) = Invoke(Fixed(), "promote", findings.Path, "--dir", regressions.Path);
        Assert.AreEqual(Program.Success, again);
        Assert.Contains("already there as ", second);

        // The input runs: green with the fix, red when the bug comes back.
        Assert.AreEqual(Program.Success, Invoke(Fixed(), "regress", "--dir", regressions.Path).ExitCode);
        Assert.AreEqual(Program.FindingsFound, Invoke(Planted(), "regress", "--dir", regressions.Path).ExitCode);
    }

    [TestMethod]
    public void Promote_Filters_SelectFindings_AndForceAddsAFailingInput()
    {
        using var findings = new TestTempDirectory();
        using var regressions = new TestTempDirectory();
        _ = Invoke(Planted(), "smoke", "--inputs", "2000", "--findings", findings.Path);

        (_, string otherTarget, _) = Invoke(Planted(), "promote", findings.Path, "--dir", regressions.Path, "--target", "recording");
        (_, string otherSignature, _) = Invoke(Planted(), "promote", findings.Path, "--dir", regressions.Path, "--signature", "0000000000000000");
        (int forced, string output, _) = Invoke(Planted(), "promote", findings.Path, "--dir", regressions.Path, "--force");
        (_, string unregistered, _) = Invoke(new TargetRegistry(), "promote", findings.Path, "--dir", regressions.Path);

        Assert.Contains("0 regression inputs added, 0 findings still fail.", otherTarget);
        Assert.Contains("0 regression inputs added, 0 findings still fail.", otherSignature);
        Assert.AreEqual(Program.Success, forced, output);
        Assert.Contains("1 regression inputs added", output);
        Assert.Contains("skipped, the target is not registered", unregistered);
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void Seeds_BuildsTheCorpusOfATargetFromFilesAndZipParts()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText("corpus/has-padded.txt", "padding q padding");
        _ = temp.WriteAllText("corpus/none.txt", "nothing here");
        _ = temp.WriteAllBytes("pkg.zip", new ZipBuilder().Add("p/one.xml", Encoding.UTF8.GetBytes("<one q=\"1\"/>")).Add("p/skip.txt", "skip q"u8.ToArray()).Build());
        string output = temp.GetPath("out", "contains-q");
        TargetRegistry registry = new TargetRegistry().Register(new ContainsTarget("contains-q", (byte)'q'));

        (int exitCode, string text, string error) = Invoke(registry, "seeds", "contains-q", "--out", output, "--from", temp.GetPath("corpus"), "--zip", temp.GetPath("pkg.zip"), "--part", ".xml");

        Assert.AreEqual(Program.Success, exitCode, error + text);
        Assert.StartsWith("contains-q: 2 seeds, ", text);
        Assert.Contains("from 3 candidates", text);
        Assert.Contains("1 SameBehaviour", text);
        string[] seeds = [.. SeedCorpus.Load(output).Select(static seed => Encoding.UTF8.GetString(seed.Span)).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(new[] { "nothing here", "q" }, seeds);
    }

    [TestMethod]
    public void Seeds_Options_ReachTheBuilder()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText("corpus/a.txt", "xxqxx");
        _ = temp.WriteAllText("corpus/b.txt", "yyyyyyyyqyyyyyyyy");
        TargetRegistry registry = new TargetRegistry().Register(new ContainsTarget("contains-q", (byte)'q'));

        (_, string text, _) = Invoke(registry, "seeds", "contains-q", "--out", temp.GetPath("o"), "--from", temp.GetPath("corpus"), "--no-minimize", "--no-distill", "--max-seed-bytes", "10", "--max-seeds", "5", "--budget", "20");

        Assert.StartsWith("contains-q: 1 seeds, 5 bytes", text);
        Assert.Contains("1 TooLarge", text);
        CollectionAssert.AreEqual(new[] { "xxqxx" }, SeedCorpus.Load(temp.GetPath("o")).Select(static seed => Encoding.UTF8.GetString(seed.Span)).ToArray());
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void Smoke_SeedsOption_RunsTheSeedFilesOfEachTargetFirst()
    {
        using var temp = new TestTempDirectory();
        _ = new SeedBuilder().AddBytes("one", "seed from a file"u8).Build().WriteTo(SeedCorpus.GetDirectory(temp.Path, "recording"));
        var recording = new RecordingTarget("recording", "built in");
        var other = new RecordingTarget("other", "other built in");
        TargetRegistry registry = new TargetRegistry().Register(recording).Register(other);

        (int exitCode, string output, string error) = Invoke(registry, "smoke", "--seeds", temp.Path, "--inputs", "2");

        Assert.AreEqual(Program.Success, exitCode, error + output);
        CollectionAssert.AreEqual(new[] { "built in", "seed from a file" }, recording.Inputs.Select(static input => Encoding.UTF8.GetString(input)).ToArray());
        Assert.AreEqual("other built in", Encoding.UTF8.GetString(other.Inputs[0]), "A target without a seed folder runs its built-in seeds only.");
    }

    [TestMethod]
    public void Smoke_WithoutTheSeedsOption_RunsOnlyTheBuiltInSeeds()
    {
        var recording = new RecordingTarget("recording", "built in");

        _ = Invoke(new TargetRegistry().Register(recording), "smoke", "--inputs", "1");

        Assert.AreEqual("built in", Encoding.UTF8.GetString(recording.Inputs.Single()));
    }
}
