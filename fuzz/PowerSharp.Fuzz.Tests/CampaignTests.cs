// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.Fuzz.Campaign;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the nightly campaign runner of T36.23.01 (FR-TST-240, NFR-TST-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CampaignTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 11, 2, 0, 0, TimeSpan.Zero);

    // ----- the plan -----

    [TestMethod]
    [Requirement("FR-TST-240")]
    [DataRow(0, 1)]
    [DataRow(1, 2)]
    [DataRow(2, 2)]
    [DataRow(3, 3)]
    [DataRow(15, 5)]
    [DataRow(255, 9)]
    [DataRow(2048, 12)]
    public void SizeUnits_IsOnePlusLogOfOnePlusTheCount(int count, int expected)
    {
        Assert.AreEqual(expected, CampaignPlanner.SizeUnits(count));
    }

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void RawWeight_MultipliesSizeByOnePlusRecentFindings_AndCapsTheFindings()
    {
        Assert.AreEqual(3, CampaignPlanner.RawWeight(3, 0));
        Assert.AreEqual(3 * 4, CampaignPlanner.RawWeight(3, 3));
        Assert.AreEqual(3 * 9, CampaignPlanner.RawWeight(3, 8));
        Assert.AreEqual(3 * 9, CampaignPlanner.RawWeight(3, 500));
    }

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void Weights_RaisesTheSmallOnesToAQuarterOfTheMean()
    {
        // Sum 112, mean 28, floor 7: the 1 and the 3 become 7.
        CollectionAssert.AreEqual(new long[] { 7, 7, 100, 8 }, CampaignPlanner.Weights([1, 3, 100, 8]));
        CollectionAssert.AreEqual(new long[] { 1, 1 }, CampaignPlanner.Weights([1, 1]));
        Assert.AreEqual(0, CampaignPlanner.Weights([]).Length);
    }

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void Slice_IsTheWeightedShareRoundedDownToAMillisecond()
    {
        Assert.AreEqual(TimeSpan.FromHours(1), CampaignPlanner.Slice(TimeSpan.FromHours(4), 1, 4));
        Assert.AreEqual(TimeSpan.FromMilliseconds(188333), CampaignPlanner.Slice(TimeSpan.FromSeconds(1130), 3, 18));
        Assert.AreEqual(TimeSpan.FromSeconds(30), CampaignPlanner.Slice(TimeSpan.FromSeconds(30), 7, 7));
        Assert.AreEqual(TimeSpan.Zero, CampaignPlanner.Slice(TimeSpan.Zero, 7, 9));
    }

    // ----- the corpus on disk -----

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void Save_WritesHashNamedFiles_RemovesTheOthers_AndKeepsForeignFiles()
    {
        using var temp = new TestTempDirectory();
        byte[] keep = [1, 2, 3];
        byte[] stale = [9, 9];
        _ = CampaignCorpus.Save(temp.Path, "alpha", [stale], 10);
        string foreign = Path.Combine(temp.Path, "alpha", "notes.txt");
        File.WriteAllText(foreign, "x");

        CorpusSave save = CampaignCorpus.Save(temp.Path, "alpha", [keep, keep, new byte[] { 4 }], 10);

        Assert.AreEqual(new CorpusSave(2, 2, 1), save);
        string[] files = [.. Directory.GetFiles(Path.Combine(temp.Path, "alpha")).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
        string[] expected = ["notes.txt", .. new[] { Hash(keep) + ".bin", Hash([4]) + ".bin" }.Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(expected.Order(StringComparer.Ordinal).ToArray(), files);
        CollectionAssert.AreEqual(keep, File.ReadAllBytes(Path.Combine(temp.Path, "alpha", Hash(keep) + ".bin")));
    }

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void Save_MoreInputsThanTheLimit_KeepsTheFirstOnes()
    {
        using var temp = new TestTempDirectory();

        CorpusSave save = CampaignCorpus.Save(temp.Path, "alpha", [new byte[] { 1 }, new byte[] { 2 }, new byte[] { 3 }], 2);

        Assert.AreEqual(2, save.Saved);
        Assert.IsTrue(File.Exists(Path.Combine(temp.Path, "alpha", Hash([1]) + ".bin")));
        Assert.IsTrue(File.Exists(Path.Combine(temp.Path, "alpha", Hash([2]) + ".bin")));
        Assert.IsFalse(File.Exists(Path.Combine(temp.Path, "alpha", Hash([3]) + ".bin")));
    }

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void Restore_ReadsTheFilesInNameOrder_AndSkipsLargeAndForeignFiles()
    {
        using var temp = new TestTempDirectory();
        _ = CampaignCorpus.Save(temp.Path, "alpha", [new byte[] { 1 }, new byte[] { 2 }], 10);
        string directory = Path.Combine(temp.Path, "alpha");
        File.WriteAllBytes(Path.Combine(directory, "big.bin"), new byte[SeedCorpusLimit + 1]);
        File.WriteAllText(Path.Combine(directory, "other.txt"), "x");

        CorpusRestore restore = CampaignCorpus.Restore(temp.Path, "alpha");

        Assert.AreEqual(1, restore.Skipped);
        byte[][] expected = [.. new byte[][] { [1], [2] }.OrderBy(static input => Hash(input), StringComparer.Ordinal)];
        Assert.HasCount(2, restore.Inputs);
        CollectionAssert.AreEqual(expected[0], restore.Inputs[0].ToArray());
        CollectionAssert.AreEqual(expected[1], restore.Inputs[1].ToArray());
        Assert.HasCount(0, CampaignCorpus.Restore(temp.Path, "missing").Inputs);
    }

    [TestMethod]
    public void IsCorpusFileName_NeedsSixteenLowercaseHexCharactersAndBin()
    {
        Assert.IsTrue(CampaignCorpus.IsCorpusFileName("0123456789abcdef.bin"));
        Assert.IsFalse(CampaignCorpus.IsCorpusFileName("0123456789ABCDEF.bin"));
        Assert.IsFalse(CampaignCorpus.IsCorpusFileName("0123456789abcde.bin"));
        Assert.IsFalse(CampaignCorpus.IsCorpusFileName("0123456789abcdef.bin.tmp"));
        Assert.IsFalse(CampaignCorpus.IsCorpusFileName("0123456789abcdeg.bin"));
    }

    // ----- the state -----

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void State_RoundTrips_AndCountsOnlyFindingsInTheWindow()
    {
        using var temp = new TestTempDirectory();
        var state = new CampaignState();
        state.AddFinding("alpha", s_now.AddDays(-1));
        state.AddFinding("alpha", s_now.AddDays(-20));
        state.AddFinding("beta", s_now.AddHours(-2));

        state.Save(temp.Path, s_now, TimeSpan.FromDays(14));
        var loaded = CampaignState.Load(temp.Path);

        Assert.IsFalse(loaded.WasDamaged);
        Assert.AreEqual(1, loaded.RecentFindings("alpha", s_now, TimeSpan.FromDays(14)));
        Assert.AreEqual(2, loaded.RecentFindings("alpha", s_now, TimeSpan.FromDays(30)));
        Assert.AreEqual(1, loaded.RecentFindings("beta", s_now, TimeSpan.FromDays(14)));
        Assert.AreEqual(0, loaded.RecentFindings("gamma", s_now, TimeSpan.FromDays(14)));
        Assert.AreEqual(0, loaded.RecentFindings("alpha", s_now.AddDays(-30), TimeSpan.FromDays(14)));
    }

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void State_Save_DropsFindingsOlderThanFourWindows_AndWritesDeterministicText()
    {
        using var temp = new TestTempDirectory();
        var state = new CampaignState();
        state.AddFinding("alpha", s_now.AddDays(-60));
        state.AddFinding("alpha", s_now.AddDays(-2));
        state.AddFinding("beta", s_now.AddDays(-100));

        state.Save(temp.Path, s_now, TimeSpan.FromDays(14));

        const string Expected = "{\n  \"schema\": 1,\n  \"findings\": {\n    \"alpha\": [\n      \"2026-12-09T02:00:00Z\"\n    ]\n  }\n}\n";
        Assert.AreEqual(Expected, File.ReadAllText(Path.Combine(temp.Path, CampaignState.FileName)));
        Assert.AreEqual(0, Directory.GetFiles(temp.Path, "*.tmp").Length);
    }

    [TestMethod]
    [DataRow("not json")]
    [DataRow("{}")]
    [DataRow("{\"findings\":{\"alpha\":[\"yesterday\"]}}")]
    [DataRow("{\"findings\":{\"alpha\":[3]}}")]
    public void State_DamagedFile_StartsEmpty(string content)
    {
        using var temp = new TestTempDirectory();
        File.WriteAllText(Path.Combine(temp.Path, CampaignState.FileName), content);

        var state = CampaignState.Load(temp.Path);

        Assert.IsTrue(state.WasDamaged);
        Assert.AreEqual(0, state.RecentFindings("alpha", s_now, TimeSpan.FromDays(14)));
    }

    // ----- the runner, with a scripted engine -----

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void Run_SpreadsTheTimeByWeight_AndGivesUnspentTimeToTheRest()
    {
        using var temp = new TestTempDirectory();
        TargetRegistry registry = new TargetRegistry()
            .Register(new RecordingTarget("alpha"))
            .Register(new RecordingTarget("beta", "a", "b", "c"))
            .Register(new RecordingTarget("gamma", "1", "2", "3", "4", "5", "6", "7", "8", "9", "a", "b", "c", "d", "e", "f"));

        // gamma found two findings a day ago, so its weight is 5 * 3; alpha 1, beta 3: the plan is 1 : 3 : 15 of 19 minutes.
        var state = new CampaignState();
        state.AddFinding("gamma", s_now.AddDays(-1));
        state.AddFinding("gamma", s_now.AddDays(-1));
        state.Save(temp.GetPath("corpus"), s_now, TimeSpan.FromDays(14));
        var engine = new ScriptedEngine((target, options) => Result(target.Name, options, elapsed: target.Name == "alpha" ? TimeSpan.FromSeconds(10) : options.MaxDuration));

        CampaignReport report = new CampaignRunner(engine, registry).Run(Settings(temp, TimeSpan.FromMinutes(19), minimize: false));

        Assert.HasCount(3, engine.Calls);
        Assert.AreEqual(TimeSpan.FromMinutes(1), engine.Calls[0].Options.MaxDuration);

        // alpha stopped after 10 s, so 1130 s are left for beta (3 of 18) and gamma (the rest).
        Assert.AreEqual(TimeSpan.FromMilliseconds(188333), engine.Calls[1].Options.MaxDuration);
        Assert.AreEqual(TimeSpan.FromMilliseconds(1_130_000 - 188_333), engine.Calls[2].Options.MaxDuration);
        CollectionAssert.AreEqual(new long[] { 1, 3, 15 }, report.Targets.Select(static target => target.Weight).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 0, 2 }, report.Targets.Select(static target => target.RecentFindings).ToArray());
        Assert.AreEqual(TimeSpan.FromMinutes(19), report.Requested);
    }

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void Run_NoTargetStarves_AndEveryTargetGetsASlice()
    {
        using var temp = new TestTempDirectory();
        var registry = new TargetRegistry();
        List<string> seeds = [];
        for (int i = 0; i < 40; i++)
        {
            seeds.Add(i.ToString(CultureInfo.InvariantCulture));
        }

        _ = registry.Register(new RecordingTarget("big", [.. seeds])).Register(new RecordingTarget("small"));
        var engine = new ScriptedEngine((target, options) => Result(target.Name, options, elapsed: options.MaxDuration));

        CampaignReport report = new CampaignRunner(engine, registry).Run(Settings(temp, TimeSpan.FromMinutes(10), minimize: false));

        // big: 40 seeds, size 1 + log2(41) = 6; small: 1. Mean 3, floor 0: small stays at 1, so 1 : 6 of 7 parts.
        Assert.AreEqual(TimeSpan.FromMilliseconds(600_000 * 6 / 7), engine.Calls[0].Options.MaxDuration);
        Assert.AreEqual("big", engine.Calls[0].Target.Name);
        Assert.AreEqual(TimeSpan.FromMilliseconds(600_000 - (600_000 * 6 / 7)), engine.Calls[1].Options.MaxDuration);
        Assert.IsTrue(report.Targets.All(static target => target.Ran));
    }

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void Run_RestoresTheEvolvedCorpus_AndSavesWhatIsNotASeed()
    {
        using var temp = new TestTempDirectory();
        byte[] restoredKept = Encoding.UTF8.GetBytes("restored-kept");
        byte[] restoredDropped = Encoding.UTF8.GetBytes("restored-dropped");
        _ = CampaignCorpus.Save(temp.GetPath("corpus"), "beta", [restoredKept, restoredDropped], 10);
        var beta = new RecordingTarget("beta", "seed1");
        TargetRegistry registry = new TargetRegistry().Register(beta);
        byte[] found = Encoding.UTF8.GetBytes("found tonight");
        var engine = new ScriptedEngine((target, options) => Result(
            target.Name,
            options,
            elapsed: TimeSpan.FromSeconds(30),
            corpus: [.. target.Seeds.Select(static seed => seed), found]));

        CampaignReport report = new CampaignRunner(engine, registry).Run(Settings(temp, TimeSpan.FromMinutes(1), minimize: false));

        // The engine ran the built-in seed, then the restored inputs, in name order.
        IReadOnlyList<ReadOnlyMemory<byte>> seeds = engine.Calls[0].Target.Seeds;
        Assert.HasCount(3, seeds);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes("seed1"), seeds[0].ToArray());
        Assert.IsTrue(seeds.Skip(1).Any(seed => seed.Span.SequenceEqual(restoredKept)));
        Assert.IsTrue(seeds.Skip(1).Any(seed => seed.Span.SequenceEqual(restoredDropped)));

        // The restored inputs are in the final corpus of the run (the scripted engine keeps its seeds), and they are not seeds of
        // the target itself, so they are saved again together with the new input. The built-in seed is not saved.
        CampaignTargetReport target = report.Targets[0];
        Assert.AreEqual(2, target.CorpusRestored);
        string[] files = [.. Directory.GetFiles(temp.GetPath("corpus", "beta"), "*.bin").Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
        string[] expected = [.. new[] { Hash(restoredKept), Hash(restoredDropped), Hash(found) }.Select(static hash => hash + ".bin").Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(expected, files);
        Assert.AreEqual(3, target.CorpusSaved);
        Assert.AreEqual(1, target.CorpusAdded);
        Assert.AreEqual(0, target.CorpusRemoved);
    }

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void Run_RestoredInputsThatTheEngineDroppedAreRemoved()
    {
        using var temp = new TestTempDirectory();
        byte[] kept = Encoding.UTF8.GetBytes("kept");
        byte[] dropped = Encoding.UTF8.GetBytes("dropped");
        _ = CampaignCorpus.Save(temp.GetPath("corpus"), "beta", [kept, dropped], 10);
        TargetRegistry registry = new TargetRegistry().Register(new RecordingTarget("beta"));

        // The engine's corpus ends without "dropped" (for instance because the corpus limit was reached).
        var engine = new ScriptedEngine((target, options) => Result(target.Name, options, elapsed: TimeSpan.FromSeconds(1), corpus: [kept]));

        CampaignReport report = new CampaignRunner(engine, registry).Run(Settings(temp, TimeSpan.FromMinutes(1), minimize: false));

        Assert.AreEqual(new CorpusSave(1, 0, 1), new CorpusSave(report.Targets[0].CorpusSaved, report.Targets[0].CorpusAdded, report.Targets[0].CorpusRemoved));
        Assert.IsTrue(File.Exists(temp.GetPath("corpus", "beta", Hash(kept) + ".bin")));
        Assert.IsFalse(File.Exists(temp.GetPath("corpus", "beta", Hash(dropped) + ".bin")));
    }

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void Run_CommittedSeedsAreRunButNotCopiedIntoTheCorpus()
    {
        using var temp = new TestTempDirectory();
        string seedRoot = temp.GetPath("seeds");
        byte[] committed = Encoding.UTF8.GetBytes("committed seed");
        _ = CampaignCorpus.Save(seedRoot, "beta", [committed], 10);
        TargetRegistry registry = new TargetRegistry().Register(new RecordingTarget("beta", "built-in"));
        byte[] found = Encoding.UTF8.GetBytes("found");
        var engine = new ScriptedEngine((target, options) => Result(target.Name, options, elapsed: TimeSpan.FromSeconds(1), corpus: [.. target.Seeds.Select(static seed => seed), found]));

        _ = new CampaignRunner(engine, registry).Run(Settings(temp, TimeSpan.FromMinutes(1), minimize: false, seedsRoot: seedRoot));

        Assert.HasCount(2, engine.Calls[0].Target.Seeds);
        string[] files = [.. Directory.GetFiles(temp.GetPath("corpus", "beta"), "*.bin").Select(Path.GetFileName)!];
        CollectionAssert.AreEqual(new[] { Hash(found) + ".bin" }, files);
    }

    [TestMethod]
    [Requirement("FR-TST-241")]
    public void Run_Findings_AreMinimizedStoredAndRemembered()
    {
        using var temp = new TestTempDirectory();
        TargetRegistry registry = new TargetRegistry().Register(new PlantedBugTarget());
        byte[] input = Encoding.UTF8.GetBytes("a long input around the BUG that the minimizer can cut down");
        var finding = Finding.Create(
            "planted-bug",
            Engine.RunInput(new PlantedBugTarget(), "BUG"u8).Verdict.Primary!,
            input,
            seed: 5,
            Engine.EngineName,
            Engine.EngineVersion,
            s_now);
        var engine = new ScriptedEngine((target, options) => Result(target.Name, options, elapsed: TimeSpan.FromSeconds(2), findings: [finding]));
        string findings = temp.GetPath("findings");

        CampaignReport first = new CampaignRunner(engine, registry).Run(Settings(temp, TimeSpan.FromMinutes(1), minimize: true, findingsRoot: findings));
        CampaignReport second = new CampaignRunner(engine, registry).Run(Settings(temp, TimeSpan.FromMinutes(1), minimize: true, findingsRoot: findings));

        var store = new FindingStore(findings);
        StoredFinding stored = store.Load().Single();
        Assert.AreEqual("planted-bug", stored.Metadata.Target);
        CollectionAssert.AreEqual("BUG"u8.ToArray(), stored.Minimized!.Value.ToArray());
        Assert.AreEqual(1, first.Findings);
        Assert.AreEqual(1, first.NewFindings);
        Assert.AreEqual(1, second.Findings);
        Assert.AreEqual(0, second.NewFindings);

        // Each run adds a finding to the state, which weights the next night.
        var state = CampaignState.Load(temp.GetPath("corpus"));
        Assert.AreEqual(2, state.RecentFindings("planted-bug", s_now, TimeSpan.FromDays(14)));
        Assert.AreEqual(1, second.Targets[0].RecentFindings);
    }

    [TestMethod]
    [Requirement("FR-TST-241")]
    public void Run_NoMinimize_StoresTheFindingAsFound()
    {
        using var temp = new TestTempDirectory();
        TargetRegistry registry = new TargetRegistry().Register(new PlantedBugTarget());
        byte[] input = Encoding.UTF8.GetBytes("xx BUG xx");
        var finding = Finding.Create("planted-bug", Engine.RunInput(new PlantedBugTarget(), "BUG"u8).Verdict.Primary!, input, 5, Engine.EngineName, Engine.EngineVersion, s_now);
        var engine = new ScriptedEngine((target, options) => Result(target.Name, options, elapsed: TimeSpan.FromSeconds(2), findings: [finding]));

        _ = new CampaignRunner(engine, registry).Run(Settings(temp, TimeSpan.FromMinutes(1), minimize: false, findingsRoot: temp.GetPath("findings")));

        StoredFinding stored = new FindingStore(temp.GetPath("findings")).Load().Single();
        Assert.IsNull(stored.Minimized);
    }

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void Run_Cancelled_SavesTheRunningTargetAndSkipsTheRest()
    {
        using var temp = new TestTempDirectory();
        TargetRegistry registry = new TargetRegistry().Register(new RecordingTarget("alpha")).Register(new RecordingTarget("beta"));
        using var cancellation = new CancellationTokenSource();
        byte[] found = [7, 7, 7];
        var engine = new ScriptedEngine((target, options) =>
        {
            cancellation.Cancel();
            return Result(target.Name, options, elapsed: TimeSpan.FromSeconds(3), corpus: [found], stop: CampaignStopReason.Cancelled);
        });

        CampaignReport report = new CampaignRunner(engine, registry).Run(Settings(temp, TimeSpan.FromMinutes(10), minimize: false), cancellation: cancellation.Token);

        Assert.IsTrue(report.Cancelled);
        Assert.HasCount(1, engine.Calls);
        Assert.IsTrue(report.Targets[0].Ran);
        Assert.IsFalse(report.Targets[1].Ran);
        Assert.AreEqual("cancelled before it started", report.Targets[1].Note);
        Assert.IsTrue(File.Exists(Path.Combine(temp.Path, "corpus", "alpha", Hash(found) + ".bin")));
    }

    [TestMethod]
    public void Run_UnknownTarget_IsRejected()
    {
        using var temp = new TestTempDirectory();
        TargetRegistry registry = new TargetRegistry().Register(new RecordingTarget("alpha"));
        var runner = new CampaignRunner(new ScriptedEngine((target, options) => Result(target.Name, options, TimeSpan.Zero)), registry);

        _ = Assert.ThrowsExactly<ArgumentException>(() => runner.Run(Settings(temp, TimeSpan.FromMinutes(1), minimize: false, targets: ["nope"])));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new CampaignRunner(new ScriptedEngine((target, options) => Result(target.Name, options, TimeSpan.Zero)), new TargetRegistry()).Run(Settings(temp, TimeSpan.FromMinutes(1), minimize: false)));
    }

    [TestMethod]
    [Requirement("FR-TST-240")]
    public void Run_NamedTargets_RunOnlyThose()
    {
        using var temp = new TestTempDirectory();
        TargetRegistry registry = new TargetRegistry().Register(new RecordingTarget("alpha")).Register(new RecordingTarget("beta")).Register(new RecordingTarget("gamma"));
        var engine = new ScriptedEngine((target, options) => Result(target.Name, options, options.MaxDuration));

        CampaignReport report = new CampaignRunner(engine, registry).Run(Settings(temp, TimeSpan.FromMinutes(2), minimize: false, targets: ["gamma", "alpha", "gamma"]));

        CollectionAssert.AreEqual(new[] { "alpha", "gamma" }, report.Targets.Select(static target => target.Target).ToArray());
    }

    [TestMethod]
    [Requirement("NFR-TST-006")]
    public void Report_RecordsExecutionsPerSecond_InJsonAndMarkdown()
    {
        using var temp = new TestTempDirectory();
        TargetRegistry registry = new TargetRegistry().Register(new RecordingTarget("alpha")).Register(new RecordingTarget("beta"));
        var engine = new ScriptedEngine((target, options) => target.Name == "alpha"
            ? Result(target.Name, options, TimeSpan.FromSeconds(20), executions: 30_000)
            : Result(target.Name, options, TimeSpan.FromSeconds(8), executions: 100, stop: CampaignStopReason.FindingLimit));

        CampaignReport report = new CampaignRunner(engine, registry).Run(Settings(temp, TimeSpan.FromMinutes(1), minimize: false));

        Assert.AreEqual(1500.0, report.Targets[0].ExecutionsPerSecond);
        Assert.AreEqual(12.5, report.Targets[1].ExecutionsPerSecond);
        using var document = JsonDocument.Parse(report.ToJson());
        JsonElement root = document.RootElement;
        Assert.AreEqual(1, root.GetProperty("schema").GetInt32());
        Assert.AreEqual(Engine.EngineName, root.GetProperty("engine").GetString());
        Assert.AreEqual(60, root.GetProperty("requestedSeconds").GetDouble());
        Assert.AreEqual(28, root.GetProperty("fuzzSeconds").GetDouble());
        Assert.AreEqual(30_100, root.GetProperty("executions").GetInt64());
        JsonElement alpha = root.GetProperty("targets")[0];
        Assert.AreEqual("alpha", alpha.GetProperty("name").GetString());
        Assert.AreEqual(1500.0, alpha.GetProperty("executionsPerSecond").GetDouble());
        Assert.AreEqual(30_000, alpha.GetProperty("executions").GetInt64());
        Assert.AreEqual("TimeLimit", alpha.GetProperty("stopReason").GetString());
        Assert.AreEqual("FindingLimit", root.GetProperty("targets")[1].GetProperty("stopReason").GetString());
        Assert.IsTrue(report.ToJson().EndsWith("}\n", StringComparison.Ordinal));
        Assert.IsFalse(report.ToJson().Contains('\r', StringComparison.Ordinal));
        Assert.AreEqual(report.ToJson(), report.ToJson());
        Assert.Contains("| alpha | Text | ", report.ToMarkdown());
        Assert.Contains("| 1500.0 |", report.ToMarkdown());
    }

    // ----- the command line, with the real engine -----

    [TestMethod]
    [DataRow("campaign")]
    [DataRow("campaign", "--corpus")]
    [DataRow("campaign", "--corpus", "c", "--hours", "0")]
    [DataRow("campaign", "--corpus", "c", "--hours", "x")]
    [DataRow("campaign", "--corpus", "c", "--hours", "1", "--seconds", "5")]
    [DataRow("campaign", "--corpus", "c", "--target", "no-such-target")]
    [DataRow("campaign", "--corpus", "c", "--seed", "x")]
    [DataRow("campaign", "--corpus", "c", "--colour", "red")]
    [DataRow("campaign", "--corpus", "c", "alpha")]
    [DataRow("campaign", "--corpus", "c", "--seeds", "no-such-folder")]
    [DataRow("campaign", "--corpus", "c", "--max-corpus", "0")]
    public void Command_BadArguments_AreUsageErrors(params string[] args)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = Program.Run(args, output, error, new TargetRegistry().Register(new RecordingTarget("alpha")));

        Assert.AreEqual(Program.UsageError, exitCode);
        Assert.Contains("PowerSharp.Fuzz:", error.ToString());
    }

    [TestMethod]
    public void Help_DescribesTheCampaignCommand()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        _ = Program.Run(["help"], output, error, new TargetRegistry());

        Assert.Contains("campaign ", output.ToString());
        Assert.Contains("--corpus <dir>", output.ToString());
    }

    [TestMethod]
    [Requirement("FR-TST-240")]
    [Requirement("NFR-TST-006")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Command_ShortCampaign_FindsTheBug_KeepsTheCorpusAndReportsRates()
    {
        using var temp = new TestTempDirectory();
        TargetRegistry registry = new TargetRegistry().Register(new PlantedBugTarget()).Register(new RecordingTarget("recording", "seed"));
        string stats = temp.GetPath("out", "campaign.json");
        string[] first = ["campaign", "--corpus", temp.GetPath("corpus"), "--findings", temp.GetPath("findings"), "--stats", stats, "--markdown", temp.GetPath("out", "campaign.md"), "--seconds", "3", "--seed", "3"];

        (int exitCode, string output) = Invoke(registry, first);

        Assert.AreEqual(Program.FindingsFound, exitCode, output);
        using var document = JsonDocument.Parse(File.ReadAllText(stats));
        JsonElement[] targets = [.. document.RootElement.GetProperty("targets").EnumerateArray()];
        CollectionAssert.AreEqual(new[] { "planted-bug", "recording" }, targets.Select(static target => target.GetProperty("name").GetString()).ToArray());
        foreach (JsonElement target in targets)
        {
            Assert.IsTrue(target.GetProperty("executions").GetInt64() > 0);
            Assert.IsTrue(target.GetProperty("executionsPerSecond").GetDouble() > 0);
            Assert.IsTrue(target.GetProperty("allocatedSeconds").GetDouble() > 0);
        }

        Assert.AreEqual(3, document.RootElement.GetProperty("seed").GetInt64());
        Assert.IsTrue(document.RootElement.GetProperty("newFindings").GetInt32() >= 1);
        Assert.IsTrue(File.Exists(temp.GetPath("out", "campaign.md")));
        string minimized = Directory.GetFiles(temp.GetPath("findings", "planted-bug"), "minimized.bin", SearchOption.AllDirectories).Single();
        CollectionAssert.AreEqual("BUG"u8.ToArray(), File.ReadAllBytes(minimized));
        int saved = Directory.GetFiles(temp.GetPath("corpus", "recording"), "*.bin").Length;
        Assert.IsTrue(saved > 0);
        Assert.AreEqual(saved, targets[1].GetProperty("corpusSaved").GetInt32());
        Assert.IsTrue(File.Exists(temp.GetPath("corpus", CampaignState.FileName)));

        // The next night restores what this night saved.
        (_, _) = Invoke(registry, ["campaign", "--corpus", temp.GetPath("corpus"), "--findings", temp.GetPath("findings"), "--stats", stats, "--seconds", "1", "--seed", "4"]);
        using var second = JsonDocument.Parse(File.ReadAllText(stats));
        JsonElement recording = second.RootElement.GetProperty("targets")[1];
        Assert.AreEqual(saved, recording.GetProperty("corpusRestored").GetInt32());
        Assert.IsTrue(recording.GetProperty("corpusSaved").GetInt32() >= saved);
        Assert.AreEqual(1, second.RootElement.GetProperty("targets")[0].GetProperty("recentFindings").GetInt32());
        Assert.AreEqual(0, second.RootElement.GetProperty("newFindings").GetInt32());
    }

    [TestMethod]
    public void DateSeed_IsTheUtcDateAsANumber()
    {
        Assert.AreEqual(20261211L, CampaignCommand.DateSeed(new DateTimeOffset(2026, 12, 11, 23, 59, 0, TimeSpan.Zero)));
        // 01:00 at +02:00 on the 12th is 23:00 UTC on the 11th.
        Assert.AreEqual(20261211L, CampaignCommand.DateSeed(new DateTimeOffset(2026, 12, 12, 1, 0, 0, TimeSpan.FromHours(2))));
    }

    // ----- helpers -----

    private const int SeedCorpusLimit = 1 << 20;

    private static (int ExitCode, string Output) Invoke(TargetRegistry registry, params string[] args)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        int exitCode = Program.Run(args, output, error, registry);
        return (exitCode, output + error.ToString());
    }

    private static string Hash(byte[] input)
    {
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(input))[..16];
    }

    private static CampaignSettings Settings(
        TestTempDirectory temp,
        TimeSpan duration,
        bool minimize,
        string? findingsRoot = null,
        string? seedsRoot = null,
        string[]? targets = null)
    {
        return new CampaignSettings
        {
            CorpusRoot = temp.GetPath("corpus"),
            SeedsRoot = seedsRoot,
            FindingsRoot = findingsRoot,
            Targets = targets ?? [],
            Duration = duration,
            Minimize = minimize,
            TimeProvider = new FixedClock(s_now),
        };
    }

    private static FuzzCampaignResult Result(
        string target,
        FuzzCampaignOptions options,
        TimeSpan elapsed,
        long executions = 1000,
        IReadOnlyList<ReadOnlyMemory<byte>>? corpus = null,
        IReadOnlyList<Finding>? findings = null,
        CampaignStopReason stop = CampaignStopReason.TimeLimit)
    {
        return new FuzzCampaignResult(target, Engine.EngineName, Engine.EngineVersion, options.Seed, executions, 3, corpus ?? [], findings ?? [], elapsed, stop);
    }

    /// <summary>An engine that records what it was asked to run and answers as the test scripts.</summary>
    private sealed class ScriptedEngine(Func<IFuzzTarget, FuzzCampaignOptions, FuzzCampaignResult> script) : IFuzzEngine
    {
        public string Name => Engine.EngineName;

        public string Version => Engine.EngineVersion;

        public List<(IFuzzTarget Target, FuzzCampaignOptions Options)> Calls { get; } = [];

        public FuzzCampaignResult Run(IFuzzTarget target, FuzzCampaignOptions options, CancellationToken cancellation = default)
        {
            Calls.Add((target, options));
            return script(target, options);
        }
    }

    /// <summary>A clock that stands still: every elapsed time is zero, so the only times in a report are the scripted ones.</summary>
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }

        public override long GetTimestamp()
        {
            return 0;
        }
    }
}
