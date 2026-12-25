// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Bench.Tests;

/// <summary>The history of the results (T35.09.06, FR-NFR-071, FR-NFR-074): runs are only added, and baselines come from the main branch on the same computer.</summary>
[TestClass]
public sealed class TrendStoreTests
{
    private static readonly DateTimeOffset s_day = new(2026, 1, 1, 2, 0, 0, TimeSpan.Zero);

    private string _folder = null!;

    private TrendStore Store => new(_folder);

    [TestInitialize]
    public void CreateFolder()
    {
        _folder = Directory.CreateTempSubdirectory("powersharp-trend-").FullName;
    }

    [TestCleanup]
    public void DeleteFolder()
    {
        Directory.Delete(_folder, recursive: true);
    }

    [TestMethod]
    public void Append_KeepsTheRun_WithCommitBranchAndComputer()
    {
        BenchmarkRun run = Run(1, "abc123", ("a", 10), ("b", 20));

        string path = Store.Append(run, "main");

        Assert.AreEqual(Path.Combine(_folder, "r2-linux-x64-cpu-4", "20260102T020000Z-abc123.json"), path);
        TrendRecord record = Store.Read("r2-linux-x64-cpu-4").Single();
        Assert.AreEqual("abc123", record.Commit);
        Assert.AreEqual("main", record.Branch);
        Assert.AreEqual("r2-linux-x64-cpu-4", record.Computer);
        Assert.AreEqual(ResultWriter.ToJson(run), ResultWriter.ToJson(record.Run));
    }

    [TestMethod]
    public void Append_OnlyAdds()
    {
        string first = Store.Append(Run(1, "aa", ("a", 10)), "main");
        byte[] before = File.ReadAllBytes(first);

        Store.Append(Run(2, "bb", ("a", 11)), "main");
        Assert.AreEqual(first, Store.Append(Run(1, "aa", ("a", 10)), "main"), "the same run again");
        Assert.ThrowsExactly<IOException>(() => Store.Append(Run(1, "aa", ("a", 5)), "main"), "another result for the same run");
        Assert.ThrowsExactly<IOException>(() => Store.Append(Run(1, "aa", ("a", 10)), "topic"), "another branch for the same run");

        CollectionAssert.AreEqual(before, File.ReadAllBytes(first));
        CollectionAssert.AreEqual(new[] { "aa", "bb" }, Store.Read("r2-linux-x64-cpu-4").Select(static record => record.Commit).ToArray());
    }

    [TestMethod]
    public void Append_WithoutCommitOrComputer_OrWithSeveral_IsRefused()
    {
        BenchmarkRun good = Run(1, "aa", ("a", 10));
        BenchmarkResult result = good.Results[0];

        Refuses(Fake.Run());
        Refuses(Run(1, "unknown", ("a", 10)));
        Refuses(Fake.Run(result, result with { Id = "b", CommitSha = "bb" }));
        Refuses(Fake.Run(result, result with { Id = "b", Environment = result.Environment with { Cpu = "other" } }));
        Refuses(Fake.Run(result with { Environment = result.Environment with { Machine = "unregistered" } }));
        Assert.IsEmpty(Directory.GetFileSystemEntries(_folder));

        void Refuses(BenchmarkRun run)
        {
            Assert.ThrowsExactly<ArgumentException>(() => Store.Append(run, "main"));
        }
    }

    [TestMethod]
    public void Baseline_IsTheNewestResultOfEachBenchmark_OfTheMainBranch()
    {
        Store.Append(Run(1, "aa", ("a", 10), ("b", 20)), "main");
        Store.Append(Run(2, "bb", ("a", 11)), "main");
        Store.Append(Run(3, "cc", ("a", 5), ("c", 7)), "topic");
        Store.Append(Run(5, "ee", ("a", 99)), "main");

        BenchmarkRun baseline = Store.Baseline(Run(4, "dd", ("a", 12)))!;

        Assert.AreEqual("a 11 bb, b 20 aa", string.Join(", ", baseline.Results.Select(static result => $"{result.Id} {result.MedianMs} {result.CommitSha}")));
    }

    [TestMethod]
    public void Baseline_IsNeverOfAnotherComputer_OrOfTheRunItself()
    {
        BenchmarkRun run = Run(2, "aa", ("a", 10));
        Store.Append(run, "main");
        BenchmarkResult result = Run(1, "bb", ("a", 1)).Results[0];
        Store.Append(Fake.Run(result with { Environment = result.Environment with { Cpu = "other" } }), "main");

        Assert.IsNull(Store.Baseline(run));
        Assert.IsNull(new TrendStore(Path.Combine(_folder, "none")).Baseline(run));
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("no JSON")]
    [DataRow("{\"schemaVersion\":\"2.0\",\"commit\":\"aa\",\"branch\":\"main\",\"computer\":\"r2-linux-x64-cpu-4\",\"timestamp\":\"2026-01-01T00:00:00+00:00\",\"run\":{\"schemaVersion\":\"1.0\",\"results\":[]}}")]
    [DataRow("{\"schemaVersion\":\"1.0\",\"commit\":\"aa\",\"branch\":\"main\",\"computer\":\"r1\",\"timestamp\":\"2026-01-01T00:00:00+00:00\",\"run\":{\"schemaVersion\":\"1.0\",\"results\":[]}}")]
    public void Read_FileThatIsNoRunOfTheComputer_FailsAndNamesIt(string text)
    {
        string path = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, "r2-linux-x64-cpu-4")).FullName, "x.json");
        File.WriteAllText(path, text);

        Assert.Contains("x.json", Assert.ThrowsExactly<JsonException>(() => Store.Read("r2-linux-x64-cpu-4")).Message);
    }

    [TestMethod]
    public void CommandLine_ComparesWithTheBaseline_AndThenAdds()
    {
        string store = Path.Combine(_folder, "store");
        Assert.AreEqual((0, "no baseline"), Trend(1, 10, "main"));
        Assert.AreEqual((0, "| a | Unchanged | 1 |"), Trend(2, 10, "main"));
        Assert.AreEqual((1, "| a | Regression | 2 |"), Trend(3, 20, "topic"));
        Assert.AreEqual((0, "| a | Unchanged | 1 |"), Trend(4, 10, "main"), "the topic branch is no baseline");
        Assert.HasCount(4, new TrendStore(store).Read("r2-linux-x64-cpu-4"));

        (int ExitCode, string Line) Trend(int day, double milliseconds, string branch)
        {
            string file = Path.Combine(_folder, "results.json");
            File.WriteAllText(file, ResultWriter.ToJson(Run(day, "a" + day, ("a", milliseconds))));
            using StringWriter output = new();
            int exitCode = BenchmarkCli.Run(["trend", file, "--store", store, "--branch", branch], new BenchmarkCatalog([]), output, output);
            string text = output.ToString();
            string? line = text.Split('\n').FirstOrDefault(static line => line.StartsWith("| a |", StringComparison.Ordinal));
            return (exitCode, line is null ? (text.Contains("no baseline", StringComparison.Ordinal) ? "no baseline" : text) : string.Join('|', line.Split('|')[..4]) + "|");
        }
    }

    [TestMethod]
    [DataRow("trend", "x.json")]
    [DataRow("trend", "x.json", "--store", "x")]
    [DataRow("trend", "no-such-file.json", "--store", "x", "--branch", "main")]
    public void CommandLine_WithoutItsValues_IsAUsageError(params string[] args)
    {
        Assert.AreEqual(2, BenchmarkCli.Run(args, new BenchmarkCatalog([]), TextWriter.Null, TextWriter.Null));
    }

    private static BenchmarkRun Run(int day, string commit, params (string Id, double Milliseconds)[] results)
    {
        return Fake.Run([.. results.Select(result => Fake.Result(result.Id, [.. Enumerable.Repeat(result.Milliseconds, 15)]) with { CommitSha = commit, Timestamp = s_day.AddDays(day) })]);
    }
}
