// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Fuzz.Regressions;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the regression inputs of T36.06.08: the layout of <c>fuzz/regressions/&lt;target&gt;/</c>, running the inputs, and turning a fixed finding into one (FR-TST-215).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RegressionCorpusTests
{
    private static readonly DateTimeOffset s_t0 = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    private static TargetRegistry Planted()
    {
        return new TargetRegistry().Register(new PlantedBugTarget());
    }

    private static TargetRegistry Fixed()
    {
        return new TargetRegistry().Register(new FixedBugTarget());
    }

    /// <summary>Stores a finding of the planted bug in a findings folder and reads it back, as <c>promote</c> sees it.</summary>
    private static StoredFinding StoreFinding(string findingsRoot, byte[] input, byte[]? minimized = null)
    {
        FuzzExecution execution = Engine.RunInput(new PlantedBugTarget(), input);
        var finding = Finding.Create("planted-bug", execution.Verdict.Primary!, input, seed: 7, Engine.EngineName, Engine.EngineVersion, s_t0);
        if (minimized is not null)
        {
            finding = finding with { Minimized = new ReadOnlyMemory<byte>(minimized) };
        }

        var store = new FindingStore(findingsRoot);
        _ = store.Add(finding);
        return store.Load().Single();
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void Scan_ReadsInputsInOrdinalOrder_AndAcceptsReadmesAndNotes()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText("README.md", "how to add an input");
        _ = temp.WriteAllBytes("planted-bug/b-second.bin", [2]);
        _ = temp.WriteAllBytes("planted-bug/a-first.bin", [1]);
        _ = temp.WriteAllText("planted-bug/a-first.json", "{}");
        _ = temp.WriteAllText("planted-bug/README.md", "notes of the target");
        _ = temp.WriteAllBytes("another/only.bin", [3]);

        RegressionScan scan = new RegressionCorpus(temp.Path).Scan();

        Assert.IsEmpty(scan.Problems);
        CollectionAssert.AreEqual(new[] { "another/only", "planted-bug/a-first", "planted-bug/b-second" }, scan.Inputs.Select(static input => input.Id).ToArray());
        CollectionAssert.AreEqual(new byte[] { 1 }, scan.Inputs[1].Content.ToArray());
        Assert.AreEqual(Path.Combine(temp.Path, "planted-bug", "a-first.bin"), scan.Inputs[1].Path);
        Assert.AreEqual("planted-bug", scan.Inputs[1].Target);
        Assert.AreEqual("a-first", scan.Inputs[1].Name);
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void Scan_FilesThatWouldNeverRun_AreProblems()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText("stray.txt", "x");
        _ = temp.WriteAllBytes("planted-bug/good.bin", [1]);
        _ = temp.WriteAllBytes("planted-bug/misnamed.dat", [1]);
        _ = temp.WriteAllBytes("planted-bug/BUG.BIN", [1]);
        _ = temp.WriteAllText("planted-bug/orphan.json", "{}");
        _ = temp.WriteAllBytes("planted-bug/nested/inner.bin", [1]);
        _ = temp.WriteAllBytes("bad name/x.bin", [1]);
        _ = temp.WriteAllBytes("planted-bug/huge.bin", new byte[RegressionCorpus.MaxInputBytes + 1]);

        RegressionScan scan = new RegressionCorpus(temp.Path).Scan();

        CollectionAssert.AreEqual(new[] { "planted-bug/good" }, scan.Inputs.Select(static input => input.Id).ToArray());
        Assert.HasCount(7, scan.Problems);
        Assert.Contains("stray.txt: only README.md and the target folders", scan.Problems[0]);
        Assert.IsTrue(scan.Problems.Any(static problem => problem.StartsWith("bad name: the folder name is not a valid target name", StringComparison.Ordinal)));
        Assert.IsTrue(scan.Problems.Any(static problem => problem.StartsWith("planted-bug/nested: a target folder holds files only", StringComparison.Ordinal)));
        Assert.IsTrue(scan.Problems.Any(static problem => problem.StartsWith("planted-bug/orphan.json: a note without an input", StringComparison.Ordinal)));
        Assert.IsTrue(scan.Problems.Any(static problem => problem.StartsWith("planted-bug/misnamed.dat: an input file has the extension .bin", StringComparison.Ordinal)));
        Assert.IsTrue(scan.Problems.Any(static problem => problem.StartsWith("planted-bug/BUG.BIN: an input file has the extension .bin", StringComparison.Ordinal)));
        Assert.IsTrue(scan.Problems.Any(static problem => problem.StartsWith("planted-bug/huge.bin: 1048577 bytes", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Scan_MissingFolder_IsAProblem()
    {
        using var temp = new TestTempDirectory();

        RegressionScan scan = new RegressionCorpus(temp.GetPath("none")).Scan();

        Assert.IsEmpty(scan.Inputs);
        Assert.HasCount(1, scan.Problems);
        Assert.Contains("does not exist", scan.Problems[0]);
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void Run_InputsThatTheTargetAccepts_Pass()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText("planted-bug/fine.bin", "hello");
        _ = temp.WriteAllText("planted-bug/also-fine.bin", "a b c");

        RegressionReport report = new RegressionCorpus(temp.Path).Run(Planted());

        Assert.IsTrue(report.Succeeded, report.Describe());
        Assert.HasCount(2, report.Results);
        Assert.AreEqual(string.Empty, report.Describe());
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void Run_InputThatStillFails_FailsTheReportWithItsKindAndSignature()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText("planted-bug/fine.bin", "hello");
        _ = temp.WriteAllText("planted-bug/back.bin", "a BUG is back");

        RegressionReport report = new RegressionCorpus(temp.Path).Run(Planted());

        Assert.IsFalse(report.Succeeded);
        RegressionResult failure = report.Failures.Single();
        Assert.AreEqual("planted-bug/back", failure.Input.Id);
        Assert.AreEqual(FindingKind.UnexpectedException, failure.Execution.Verdict.Primary!.Kind);
        Assert.StartsWith("planted-bug/back: UnexpectedException " + failure.Execution.Verdict.Primary.Signature.Hash + ": ", failure.Failure!);
        Assert.StartsWith("failed: planted-bug/back: UnexpectedException ", report.Describe());
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void Run_InputsAreRunWithTheLimitsAndTheScopeOfACampaign()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText("recording/x.bin", "abc");
        var target = new RecordingTarget("recording");

        RegressionReport report = new RegressionCorpus(temp.Path).Run(new TargetRegistry().Register(target));

        Assert.IsTrue(report.Succeeded);
        CollectionAssert.AreEqual("abc"u8.ToArray(), target.Inputs.Single());
        Assert.IsTrue(ReferenceEquals(Primitives.Limits.ResourceLimits.Untrusted, target.Limits.Single()));
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void Run_TargetThatIsNotRegistered_IsAProblemAndNotSilentlySkipped()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText("renamed-target/x.bin", "abc");

        RegressionReport report = new RegressionCorpus(temp.Path).Run(Planted());

        Assert.IsFalse(report.Succeeded);
        Assert.IsEmpty(report.Results);
        Assert.Contains("renamed-target/x: no target named 'renamed-target' is registered", report.Problems.Single());
    }

    [TestMethod]
    public void Run_TargetFilter_RunsOnlyThatTargetsInputs_ButStillChecksTheLayout()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText("planted-bug/back.bin", "BUG");
        _ = temp.WriteAllText("recording/x.bin", "abc");
        _ = temp.WriteAllText("stray.txt", "x");
        TargetRegistry registry = Planted().Register(new RecordingTarget("recording"));

        RegressionReport recording = new RegressionCorpus(temp.Path).Run(registry, "recording");

        Assert.HasCount(1, recording.Results);
        Assert.AreEqual("recording/x", recording.Results[0].Input.Id);
        Assert.IsEmpty(recording.Failures);
        Assert.HasCount(1, recording.Problems);
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void Add_FixedFinding_WritesTheMinimizedInputAndTheNote_AndItThenRuns()
    {
        using var findings = new TestTempDirectory();
        using var regressions = new TestTempDirectory();
        StoredFinding stored = StoreFinding(findings.Path, "a long input with a BUG in it"u8.ToArray(), minimized: "BUG"u8.ToArray());
        var corpus = new RegressionCorpus(regressions.Path);

        RegressionAddResult result = corpus.Add(new FixedBugTarget(), stored);

        Assert.AreEqual(RegressionAction.Added, result.Action);
        string expectedName = stored.Signature.Hash + "-" + Convert.ToHexStringLower(SHA256.HashData("BUG"u8))[..8];
        Assert.AreEqual(expectedName, RegressionCorpus.NameOf(stored.Signature, "BUG"u8));
        Assert.AreEqual(Path.Combine(regressions.Path, "planted-bug", expectedName + ".bin"), result.Path);
        CollectionAssert.AreEqual("BUG"u8.ToArray(), File.ReadAllBytes(result.Path));
        var note = FindingMetadata.Parse(File.ReadAllText(Path.Combine(regressions.Path, "planted-bug", expectedName + ".json")));
        Assert.AreEqual(stored.Metadata, note);
        Assert.AreEqual(0, Directory.GetFiles(Path.Combine(regressions.Path, "planted-bug"), "*.tmp").Length);

        // The new input is a regression test: green with the fix, red with the bug.
        Assert.IsTrue(corpus.Run(Fixed()).Succeeded);
        RegressionReport withBug = corpus.Run(Planted());
        Assert.IsFalse(withBug.Succeeded);
        Assert.AreEqual(stored.Signature.Hash, withBug.Failures.Single().Execution.Verdict.Primary!.Signature.Hash);
    }

    [TestMethod]
    public void Add_FindingWithoutMinimizedInput_UsesTheInput_AndAddingAgainChangesNothing()
    {
        using var findings = new TestTempDirectory();
        using var regressions = new TestTempDirectory();
        StoredFinding stored = StoreFinding(findings.Path, "x BUG y"u8.ToArray());
        var corpus = new RegressionCorpus(regressions.Path);

        RegressionAddResult first = corpus.Add(new FixedBugTarget(), stored);
        DateTime written = File.GetLastWriteTimeUtc(first.Path);
        RegressionAddResult second = corpus.Add(new FixedBugTarget(), stored);

        Assert.AreEqual(RegressionAction.Added, first.Action);
        CollectionAssert.AreEqual("x BUG y"u8.ToArray(), File.ReadAllBytes(first.Path));
        Assert.AreEqual(RegressionAction.AlreadyPresent, second.Action);
        Assert.AreEqual(first.Path, second.Path);
        Assert.AreEqual(written, File.GetLastWriteTimeUtc(first.Path));
        Assert.HasCount(2, Directory.GetFiles(Path.Combine(regressions.Path, "planted-bug")));
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void Add_TwoInputsOfOneSignature_AreBothKept()
    {
        using var findings = new TestTempDirectory();
        using var regressions = new TestTempDirectory();
        StoredFinding first = StoreFinding(findings.Path, "BUG one"u8.ToArray());
        var corpus = new RegressionCorpus(regressions.Path);
        _ = corpus.Add(new FixedBugTarget(), first);

        using var otherFindings = new TestTempDirectory();
        StoredFinding second = StoreFinding(otherFindings.Path, "BUG two"u8.ToArray());
        _ = corpus.Add(new FixedBugTarget(), second);

        Assert.AreEqual(first.Signature.Hash, second.Signature.Hash);
        Assert.HasCount(2, corpus.Scan().Inputs);
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void Add_FindingThatStillFails_IsNotWritten_UnlessForced()
    {
        using var findings = new TestTempDirectory();
        using var regressions = new TestTempDirectory();
        StoredFinding stored = StoreFinding(findings.Path, "BUG"u8.ToArray());
        var corpus = new RegressionCorpus(regressions.Path);

        RegressionAddResult refused = corpus.Add(new PlantedBugTarget(), stored);

        Assert.AreEqual(RegressionAction.StillFailing, refused.Action);
        Assert.IsFalse(File.Exists(refused.Path));
        Assert.IsFalse(Directory.Exists(Path.Combine(regressions.Path, "planted-bug")));
        Assert.AreEqual(FindingKind.UnexpectedException, refused.Execution.Verdict.Primary!.Kind);

        RegressionAddResult forced = corpus.Add(new PlantedBugTarget(), stored, allowFailing: true);

        Assert.AreEqual(RegressionAction.Added, forced.Action);
        Assert.IsTrue(File.Exists(forced.Path));
    }

    [TestMethod]
    public void Add_WrongTarget_OrOversizedInput_IsRejected()
    {
        using var findings = new TestTempDirectory();
        using var regressions = new TestTempDirectory();
        StoredFinding stored = StoreFinding(findings.Path, "BUG"u8.ToArray());
        var corpus = new RegressionCorpus(regressions.Path);

        _ = Assert.ThrowsExactly<ArgumentException>(() => corpus.Add(new RecordingTarget("recording"), stored));

        StoredFinding huge = stored with { Input = new byte[RegressionCorpus.MaxInputBytes + 1], Minimized = null };
        _ = Assert.ThrowsExactly<ArgumentException>(() => corpus.Add(new FixedBugTarget(), huge));
    }

    [TestMethod]
    public void NameOf_IsTheSignatureAndTheStartOfTheContentHash()
    {
        // SHA-256 of "abc" is ba7816bf 8f01cfea 414140de 5dae2223 b00361a3 96177a9c b410ff61 f20015ad (FIPS 180-4 example).
        FuzzExecution execution = Engine.RunInput(new PlantedBugTarget(), "BUG"u8);

        string name = RegressionCorpus.NameOf(execution.Verdict.Primary!.Signature, "abc"u8);

        Assert.AreEqual(execution.Verdict.Primary.Signature.Hash + "-ba7816bf", name);
        Assert.AreEqual(StackSignature.HashLength + 1 + 8, name.Length);
    }

    [TestMethod]
    public void FindDefaultRoot_FromTheTestAssembly_FindsTheRepositoryFolder()
    {
        string? root = RegressionCorpus.FindDefaultRoot();

        Assert.IsNotNull(root);
        Assert.AreEqual("regressions", Path.GetFileName(root));
        Assert.AreEqual("fuzz", Path.GetFileName(Path.GetDirectoryName(root)));
    }
}
