// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Campaign;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests;

/// <summary>Tests of the campaign statistics of T36.23.03 (FR-TST-242, FR-TST-243): the history of runs, the cumulative fuzzing time, the time since the last finding and the trend.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FuzzStatisticsTests
{
    private static readonly DateTimeOffset s_night1 = new(2026, 12, 10, 6, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_night2 = new(2026, 12, 11, 6, 0, 0, TimeSpan.Zero);

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void Add_FirstRun_RecordsTheTotalsAndTheTimeSinceTheLastFinding()
    {
        var statistics = new FuzzStatistics();
        FuzzTargetSample alpha = Sample("alpha", seconds: 3600, executions: 7_200_000, rate: 2000, findings: 0);
        FuzzTargetSample beta = Sample("beta", seconds: 1800, executions: 900_000, rate: 500, findings: 2);

        FuzzRunStatistics stored = statistics.Add(Run(s_night1, alpha, beta));

        Assert.IsNull(stored.Targets[0].SecondsSinceLastFinding, "alpha never had a finding");
        Assert.AreEqual(0.0, stored.Targets[1].SecondsSinceLastFinding, "beta had one in this very run");
        FuzzCumulative a = statistics.CumulativeOf("alpha")!;
        Assert.AreEqual(3600.0, a.FuzzSeconds);
        Assert.AreEqual(7_200_000L, a.Executions);
        Assert.AreEqual(1, a.Runs);
        Assert.IsNull(a.LastFinding);
        Assert.AreEqual(s_night1, statistics.CumulativeOf("beta")!.LastFinding);
        Assert.IsNull(statistics.CumulativeOf("gamma"));
        Assert.HasCount(1, statistics.Runs);
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    [Requirement("FR-TST-243")]
    public void Add_SecondRun_AddsUpTheHoursAndCountsTheTimeFromTheLastFinding()
    {
        var statistics = new FuzzStatistics();
        _ = statistics.Add(Run(s_night1, Sample("alpha", 3600, 1, 1, findings: 0), Sample("beta", 1800, 1, 1, findings: 2)));

        FuzzRunStatistics stored = statistics.Add(Run(s_night2, Sample("alpha", 7200, 1, 1, findings: 0), Sample("beta", 1800.5, 1, 1, findings: 0)));

        Assert.AreEqual(10_800.0, statistics.CumulativeOf("alpha")!.FuzzSeconds);
        Assert.AreEqual(TimeSpan.FromHours(3), statistics.CumulativeOf("alpha")!.FuzzTime);
        Assert.AreEqual(3600.5, statistics.CumulativeOf("beta")!.FuzzSeconds);
        Assert.AreEqual(2, statistics.CumulativeOf("beta")!.Runs);
        Assert.IsNull(stored.Targets[0].SecondsSinceLastFinding);
        Assert.AreEqual(86_400.0, stored.Targets[1].SecondsSinceLastFinding, "one day after the night of the finding");
        Assert.AreEqual(TimeSpan.FromHours(30), statistics.SinceLastFinding("beta", s_night2.AddHours(6)));
        Assert.AreEqual(TimeSpan.Zero, statistics.SinceLastFinding("beta", s_night1.AddHours(-1)), "a moment before the finding is no negative time");
        Assert.IsNull(statistics.SinceLastFinding("alpha", s_night2));
        Assert.IsNull(statistics.SinceLastFinding("gamma", s_night2));
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void Add_TargetThatDidNotRun_KeepsItsTotals()
    {
        var statistics = new FuzzStatistics();
        _ = statistics.Add(Run(s_night1, Sample("alpha", 100, 5, 1, findings: 1), Sample("beta", 100, 5, 1, findings: 0)));

        _ = statistics.Add(Run(s_night2, Sample("beta", 50, 5, 1, findings: 0)));

        Assert.AreEqual(1, statistics.CumulativeOf("alpha")!.Runs);
        Assert.AreEqual(100.0, statistics.CumulativeOf("alpha")!.FuzzSeconds);
        Assert.AreEqual(s_night1, statistics.CumulativeOf("alpha")!.LastFinding);
        Assert.AreEqual(150.0, statistics.CumulativeOf("beta")!.FuzzSeconds);
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void Add_KeepsTheNewestRuns_AndAllTheCumulativeNumbers()
    {
        var statistics = new FuzzStatistics();
        DateTimeOffset start = s_night1;
        for (int i = 0; i < FuzzStatistics.MaxRuns + 5; i++)
        {
            _ = statistics.Add(Run(start.AddDays(i), Sample("alpha", 10, 100, 10, findings: 0)));
        }

        Assert.HasCount(FuzzStatistics.MaxRuns, statistics.Runs);
        Assert.AreEqual(start.AddDays(5), statistics.Runs[0].Finished, "the five oldest runs are gone");
        Assert.AreEqual(start.AddDays(FuzzStatistics.MaxRuns + 4), statistics.Runs[^1].Finished);
        Assert.AreEqual(FuzzStatistics.MaxRuns + 5, statistics.CumulativeOf("alpha")!.Runs);
        Assert.AreEqual((FuzzStatistics.MaxRuns + 5) * 10.0, statistics.CumulativeOf("alpha")!.FuzzSeconds);
    }

    [TestMethod]
    public void Add_DuplicateTargetOrBadNumbers_AreRejected()
    {
        var statistics = new FuzzStatistics();

        _ = Assert.ThrowsExactly<ArgumentException>(() => statistics.Add(Run(s_night1, Sample("alpha", 1, 1, 1, 0), Sample("alpha", 1, 1, 1, 0))));
        _ = Assert.ThrowsExactly<ArgumentException>(() => statistics.Add(Run(s_night1, Sample("", 1, 1, 1, 0))));
        _ = Assert.ThrowsExactly<ArgumentException>(() => statistics.Add(Run(s_night1, Sample("alpha", -1, 1, 1, 0))));
        _ = Assert.ThrowsExactly<ArgumentException>(() => statistics.Add(Run(s_night1, Sample("alpha", 1, 1, double.NaN, 0))));
        _ = Assert.ThrowsExactly<ArgumentException>(() => statistics.Add(Run(s_night1, Sample("alpha", 1, -1, 1, 0))));
        Assert.HasCount(0, statistics.Runs);
        Assert.AreEqual(0, statistics.Cumulative.Count);
    }

    // ----- the trend -----

    [TestMethod]
    [Requirement("FR-TST-242")]
    [DataRow(2000.0, 1500.0, -25.0, FuzzRateTrend.Falling)]
    [DataRow(2000.0, 2400.0, 20.0, FuzzRateTrend.Rising)]
    [DataRow(2000.0, 2200.0, 10.0, FuzzRateTrend.Steady)]
    [DataRow(2000.0, 1800.0, -10.0, FuzzRateTrend.Steady)]
    [DataRow(2000.0, 2000.0, 0.0, FuzzRateTrend.Steady)]
    [DataRow(2000.0, 1999.0, -0.05, FuzzRateTrend.Steady)]
    public void TrendOf_ComparesTheRateWithThePreviousRun(double before, double after, double expectedPercent, FuzzRateTrend expected)
    {
        var statistics = new FuzzStatistics();
        _ = statistics.Add(Run(s_night1, Sample("alpha", 100, 1, before, 0, corpus: 100, behaviours: 10)));
        _ = statistics.Add(Run(s_night2, Sample("alpha", 100, 1, after, 0, corpus: 130, behaviours: 9)));

        FuzzTrend trend = statistics.TrendOf("alpha");

        Assert.AreEqual(expected, trend.Rate);
        Assert.AreEqual(expectedPercent, trend.RateChangePercent);
        Assert.AreEqual(30, trend.CorpusChange);
        Assert.AreEqual(-1, trend.BehaviourChange);
        Assert.AreEqual(2, trend.Runs);
        Assert.AreEqual(after, trend.Latest!.ExecutionsPerSecond);
        Assert.AreEqual(before, trend.Previous!.ExecutionsPerSecond);
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void TrendOf_OneRunOrNone_IsUnknown_AndAPreviousRateOfZeroHasNoPercentage()
    {
        var statistics = new FuzzStatistics();
        _ = statistics.Add(Run(s_night1, Sample("alpha", 100, 0, 0, 0)));

        FuzzTrend single = statistics.TrendOf("alpha");
        Assert.AreEqual(FuzzRateTrend.Unknown, single.Rate);
        Assert.IsNull(single.Previous);
        Assert.IsNull(single.RateChangePercent);
        Assert.AreEqual(1, single.Runs);

        FuzzTrend none = statistics.TrendOf("beta");
        Assert.AreEqual(0, none.Runs);
        Assert.IsNull(none.Latest);

        _ = statistics.Add(Run(s_night2, Sample("alpha", 100, 5, 50, 0)));
        FuzzTrend fromZero = statistics.TrendOf("alpha");
        Assert.IsNull(fromZero.RateChangePercent);
        Assert.AreEqual(FuzzRateTrend.Unknown, fromZero.Rate);
        Assert.AreEqual(0, fromZero.CorpusChange);
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void TrendOf_SkipsRunsInWhichTheTargetDidNotRun()
    {
        var statistics = new FuzzStatistics();
        _ = statistics.Add(Run(s_night1, Sample("alpha", 100, 1, 1000, 0)));
        _ = statistics.Add(Run(s_night1.AddDays(1), Sample("beta", 100, 1, 1, 0)));
        _ = statistics.Add(Run(s_night1.AddDays(2), Sample("alpha", 100, 1, 1500, 0)));

        FuzzTrend trend = statistics.TrendOf("alpha");

        Assert.AreEqual(50.0, trend.RateChangePercent);
        Assert.AreEqual(FuzzRateTrend.Rising, trend.Rate);
    }

    // ----- the file -----

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void ToJson_IsTheDocumentedLayout_Indented_WithLfLineEnds()
    {
        var statistics = new FuzzStatistics();
        _ = statistics.Add(new FuzzRunStatistics(
            new DateTimeOffset(2026, 12, 11, 2, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 11, 6, 0, 0, TimeSpan.Zero),
            20261211,
            "powersharp-fuzz-engine",
            "1.0",
            false,
            [new FuzzTargetSample("alpha", 3600, 7_200_000, 2000, 50, 120, 1, 1, null)]));

        const string Expected = """
            {
              "schema": 1,
              "cumulative": {
                "alpha": {
                  "fuzzSeconds": 3600,
                  "executions": 7200000,
                  "runs": 1,
                  "lastFinding": "2026-12-11T06:00:00Z"
                }
              },
              "runs": [
                {
                  "started": "2026-12-11T02:00:00Z",
                  "finished": "2026-12-11T06:00:00Z",
                  "seed": 20261211,
                  "engine": "powersharp-fuzz-engine",
                  "engineVersion": "1.0",
                  "cancelled": false,
                  "targets": [
                    {
                      "name": "alpha",
                      "seconds": 3600,
                      "executions": 7200000,
                      "executionsPerSecond": 2000,
                      "behaviours": 50,
                      "corpusSize": 120,
                      "findings": 1,
                      "newFindings": 1,
                      "secondsSinceLastFinding": 0
                    }
                  ]
                }
              ]
            }

            """;
        Assert.AreEqual(Expected.Replace("\r\n", "\n", StringComparison.Ordinal), statistics.ToJson());
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void SaveAndLoad_RoundTrip_TheHistoryAndTheTotals()
    {
        using var temp = new TestTempDirectory();
        var statistics = new FuzzStatistics();
        _ = statistics.Add(Run(s_night1, Sample("beta", 1800, 900_000, 500.25, 2, corpus: 40, behaviours: 20, newFindings: 1), Sample("alpha", 3600, 7_200_000, 2000, 0)));
        _ = statistics.Add(Run(s_night2, Sample("alpha", 7200, 11_520_000, 1600, 0)) with { Cancelled = true, Seed = -5 });
        statistics.Save(temp.GetPath("corpus"));

        var loaded = FuzzStatistics.Load(temp.GetPath("corpus"));

        Assert.IsFalse(loaded.WasDamaged);
        Assert.AreEqual(statistics.ToJson(), loaded.ToJson());
        Assert.HasCount(2, loaded.Runs);
        Assert.IsTrue(loaded.Runs[1].Cancelled);
        Assert.AreEqual(-5L, loaded.Runs[1].Seed);
        Assert.AreEqual(s_night1, loaded.CumulativeOf("beta")!.LastFinding);
        Assert.AreEqual(10_800.0, loaded.CumulativeOf("alpha")!.FuzzSeconds);
        Assert.AreEqual(500.25, loaded.Runs[0].Targets[0].ExecutionsPerSecond);
        Assert.IsNull(loaded.Runs[1].Targets[0].SecondsSinceLastFinding, "alpha has no finding");
        Assert.AreEqual(0.0, loaded.Runs[0].Targets[0].SecondsSinceLastFinding, "beta had two findings in the first run");
        Assert.IsFalse(File.Exists(temp.GetPath("corpus", FuzzStatistics.FileName + ".tmp")));
        byte[] bytes = File.ReadAllBytes(temp.GetPath("corpus", FuzzStatistics.FileName));
        Assert.AreNotEqual((byte)0xEF, bytes[0], "no byte order mark");
        Assert.AreEqual((byte)'\n', bytes[^1]);
        Assert.IsFalse(Encoding.UTF8.GetString(bytes).Contains('\r', StringComparison.Ordinal));
    }

    [TestMethod]
    public void Load_NoFile_IsAnEmptyHistory()
    {
        using var temp = new TestTempDirectory();

        var loaded = FuzzStatistics.Load(temp.GetPath("nothing"));

        Assert.IsFalse(loaded.WasDamaged);
        Assert.HasCount(0, loaded.Runs);
        Assert.AreEqual(0, loaded.Cumulative.Count);
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    [DataRow("not json")]
    [DataRow("")]
    [DataRow("[]")]
    [DataRow("{\"schema\":2,\"cumulative\":{},\"runs\":[]}")]
    [DataRow("{\"schema\":1,\"runs\":[]}")]
    [DataRow("{\"schema\":1,\"cumulative\":{\"a\":{\"fuzzSeconds\":-1,\"executions\":1,\"runs\":1}},\"runs\":[]}")]
    [DataRow("{\"schema\":1,\"cumulative\":{\"a\":{\"fuzzSeconds\":1,\"executions\":1,\"runs\":1,\"lastFinding\":\"yesterday\"}},\"runs\":[]}")]
    [DataRow("{\"schema\":1,\"cumulative\":{\"\":{\"fuzzSeconds\":1,\"executions\":1,\"runs\":1}},\"runs\":[]}")]
    [DataRow("{\"schema\":1,\"cumulative\":{},\"runs\":[{\"started\":\"2026-12-11T02:00:00Z\"}]}")]
    public void Load_DamagedFile_StartsEmpty_AndSaveKeepsTheDamagedFileAside(string content)
    {
        using var temp = new TestTempDirectory();
        string root = temp.GetPath("corpus");
        _ = Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, FuzzStatistics.FileName), content);

        var loaded = FuzzStatistics.Load(root);

        Assert.IsTrue(loaded.WasDamaged);
        Assert.HasCount(0, loaded.Runs);
        Assert.AreEqual(0, loaded.Cumulative.Count);

        _ = loaded.Add(Run(s_night1, Sample("alpha", 10, 10, 1, 0)));
        loaded.Save(root);
        Assert.AreEqual(content, File.ReadAllText(Path.Combine(root, FuzzStatistics.DamagedFileName)));
        Assert.IsFalse(FuzzStatistics.Load(root).WasDamaged);

        // A second save does not move the good file over the damaged copy.
        loaded.Save(root);
        Assert.AreEqual(content, File.ReadAllText(Path.Combine(root, FuzzStatistics.DamagedFileName)));
        Assert.HasCount(1, FuzzStatistics.Load(root).Runs);
    }

    // ----- the report -----

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void ToMarkdown_ShowsEachTargetWithItsTrend()
    {
        var statistics = new FuzzStatistics();
        _ = statistics.Add(Run(
            s_night1,
            Sample("alpha", 3600, 7_200_000, 2000, 0, corpus: 120, behaviours: 50),
            Sample("beta", 1800, 900_000, 500, 2, corpus: 40, behaviours: 20, newFindings: 2)));
        _ = statistics.Add(Run(
            s_night2,
            Sample("alpha", 7200, 11_520_000, 1600, 0, corpus: 150, behaviours: 55),
            Sample("beta", 1800, 990_000, 550, 0, corpus: 45, behaviours: 20)));

        const string Expected = """
            ### Fuzzing statistics

            Latest run: 2026-12-11T06:00:00Z. Targets: 2. Runs recorded: 2.

            | Target | Inputs/s | Change | Corpus | Change | Behaviours | Findings | Since last finding | Fuzzed in all runs |
            |---|---:|---:|---:|---:|---:|---:|---|---:|
            | alpha | 1600.0 | -20.0% | 150 | +30 | 55 | 0 (0 new) | never | 3.00 h |
            | beta | 550.0 | +10.0% | 45 | +5 | 20 | 0 (0 new) | 24.0 h | 1.00 h |

            """;
        Assert.AreEqual(Expected.Replace("\r\n", "\n", StringComparison.Ordinal), statistics.ToMarkdown());
    }

    [TestMethod]
    public void ToMarkdown_FirstRunHasNoChange_AndEmptyHistoryIsSaid()
    {
        var statistics = new FuzzStatistics();
        StringAssert.Contains(statistics.ToMarkdown(), "No campaign has been recorded yet.", StringComparison.Ordinal);

        _ = statistics.Add(Run(s_night1, Sample("a|b", 3600, 7_200_000, 2000, 1, corpus: 120, behaviours: 50, newFindings: 1)));

        StringAssert.Contains(statistics.ToMarkdown(), "| a\\|b | 2000.0 | n/a | 120 | n/a | 50 | 1 (1 new) | this run | 1.00 h |\n", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    [DataRow(null, "never")]
    [DataRow(0.0, "this run")]
    [DataRow(90.0, "1.5 min")]
    [DataRow(3599.0, "60.0 min")]
    [DataRow(3600.0, "1.0 h")]
    [DataRow(171_000.0, "47.5 h")]
    [DataRow(172_800.0, "2.0 d")]
    [DataRow(1_296_000.0, "15.0 d")]
    public void FormatSince_PicksMinutesHoursOrDays(double? seconds, string expected)
    {
        Assert.AreEqual(expected, FuzzStatistics.FormatSince(seconds));
    }

    // ----- helpers -----

    private static FuzzRunStatistics Run(DateTimeOffset finished, params FuzzTargetSample[] targets)
    {
        return new FuzzRunStatistics(finished.AddHours(-4), finished, 7, "engine", "1.0", false, targets);
    }

    private static FuzzTargetSample Sample(
        string target,
        double seconds,
        long executions,
        double rate,
        int findings,
        int corpus = 10,
        int behaviours = 3,
        int newFindings = 0)
    {
        return new FuzzTargetSample(target, seconds, executions, rate, behaviours, corpus, findings, newFindings, null);
    }
}
