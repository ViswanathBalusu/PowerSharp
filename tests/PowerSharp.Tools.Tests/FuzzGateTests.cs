// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Campaign;
using PowerSharp.Fuzz.Release;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of the release fuzzing gate of T36.23.04 (FR-TST-243, goal G8): 24 cumulative campaign hours and no open findings for every registered
/// target, only for a stable version of 1.0.0 or later, and refusing whenever the evidence is missing.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FuzzGateTests
{
    private const double Day = 24 * 3600;

    private static readonly DateTimeOffset s_start = new(2026, 12, 1, 6, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlySet<string> s_noReports = new HashSet<string>(StringComparer.Ordinal);

    [TestMethod]
    [Requirement("FR-TST-243")]
    [DataRow("1.0.0", true)]
    [DataRow("v1.0.0", true)]
    [DataRow("1.4.12", true)]
    [DataRow("v2.0.0+build.5", true)]
    [DataRow("1.0.0-rc.1", false)]
    [DataRow("v1.0.0-preview.2", false)]
    [DataRow("0.9.9", false)]
    [DataRow("v0.0.1-preview.1", false)]
    public void Applies_StableVersionOfOneOrLater_IsTheOnlyOneThatApplies(string version, bool expected)
    {
        Assert.AreEqual(expected, FuzzGate.Applies(version));
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    [DataRow("")]
    [DataRow("1.0")]
    [DataRow("latest")]
    [DataRow("1.0.0-")]
    [DataRow("1.0.0.0")]
    [DataRow("v1.x.0")]
    [DataRow("99999999999.0.0")]
    public void Applies_NotAVersion_Throws(string version)
    {
        _ = Assert.ThrowsExactly<FormatException>(() => FuzzGate.Applies(version));
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Evaluate_PreviewVersion_DoesNotApply_EvenWithoutAnyStatistics()
    {
        FuzzGateReport report = FuzzGate.Evaluate("v0.0.1-preview.1", ["alpha"], new FuzzStatistics(), s_noReports);

        Assert.IsFalse(report.Applies);
        Assert.IsTrue(report.Passed);
        Assert.IsEmpty(report.Targets);
        StringAssert.Contains(report.ToMarkdown(), "does not apply", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Evaluate_Enforced_AppliesToAPreviewVersion()
    {
        FuzzGateReport report = FuzzGate.Evaluate("1.0.0-rc.1", ["alpha"], new FuzzStatistics(), s_noReports, enforce: true);

        Assert.IsTrue(report.Applies);
        Assert.IsFalse(report.Passed);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Evaluate_EveryTargetHas24HoursAndNothingIsOpen_Passes()
    {
        // 5 nights of 17,280 s are 86,400 s, exactly 24 hours; beta ran 30 hours in 3 nights of 36,000 s.
        FuzzStatistics statistics = Nights(5, night => Sample("alpha", 17_280), night => Sample("beta", 0));
        AddNights(statistics, 3, 5, night => Sample("beta", 36_000));

        FuzzGateReport report = FuzzGate.Evaluate("v1.0.0", ["beta", "alpha"], statistics, s_noReports);

        Assert.IsTrue(report.Applies);
        Assert.IsTrue(report.Passed, report.ToMarkdown());
        Assert.AreEqual(2, report.Targets.Count);
        Assert.AreEqual("alpha", report.Targets[0].Target, "targets are listed in ordinal order");
        Assert.AreEqual(Day, report.Targets[0].FuzzSeconds);
        Assert.AreEqual(Day * 1.25, report.Targets[1].FuzzSeconds);
        Assert.AreEqual(TimeSpan.FromHours(24), report.Targets[0].Fuzzed);
        Assert.AreEqual(5, report.Targets[0].Runs);
        StringAssert.Contains(report.ToMarkdown(), "Result: passed.", StringComparison.Ordinal);
        StringAssert.Contains(report.ToMarkdown(), "| alpha | 24.00 | 5 | 0 | 0 | ok |", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Evaluate_OneTargetBelow24Hours_Refuses_AndNamesTheMissingTime()
    {
        FuzzStatistics statistics = Nights(2, night => Sample("alpha", Day / 2), night => Sample("beta", 41_400));

        FuzzGateReport report = FuzzGate.Evaluate("1.0.0", ["alpha", "beta"], statistics, s_noReports);

        Assert.IsFalse(report.Passed);
        Assert.IsTrue(report.Targets[0].Passed, "alpha ran 24 hours in 2 nights");
        Assert.IsFalse(report.Targets[1].Passed, "beta ran 23 hours in 2 nights");
        Assert.AreEqual("needs 1.00 more hours", Only(report.Targets[1].Problems));
        StringAssert.Contains(report.ToMarkdown(), "| beta | 23.00 | 2 | 0 | 0 | needs 1.00 more hours |", StringComparison.Ordinal);
        StringAssert.Contains(report.ToMarkdown(), "Result: refused.", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Evaluate_RegisteredTargetThatNeverRan_Refuses_AndTargetThatLeftTheRegistryIsIgnored()
    {
        FuzzStatistics statistics = Nights(1, night => Sample("alpha", Day), night => Sample("retired", 10 * Day));

        FuzzGateReport report = FuzzGate.Evaluate("1.0.0", ["alpha", "new-target"], statistics, s_noReports);

        Assert.IsFalse(report.Passed);
        Assert.AreEqual(2, report.Targets.Count, "retired is not registered, so it has no row");
        Assert.IsTrue(report.Targets[0].Passed);
        Assert.AreEqual(0.0, report.Targets[1].FuzzSeconds);
        Assert.AreEqual(0, report.Targets[1].Runs);
        Assert.AreEqual("needs 24.00 more hours", Only(report.Targets[1].Problems));
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    [Requirement("FR-TST-242")]
    public void Evaluate_CumulativeTimeIsNotTrimmedWithTheOldRuns()
    {
        // 130 nights of 720 s are 93,600 s = 26 hours, although the statistics keep only the newest 120 runs.
        FuzzStatistics statistics = Nights(130, night => Sample("alpha", 720));
        Assert.HasCount(FuzzStatistics.MaxRuns, statistics.Runs);

        FuzzGateReport report = FuzzGate.Evaluate("1.0.0", ["alpha"], statistics, s_noReports);

        Assert.IsTrue(report.Passed, report.ToMarkdown());
        Assert.AreEqual(93_600.0, report.Targets[0].FuzzSeconds);
        Assert.AreEqual(130, report.Targets[0].Runs);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Evaluate_OpenReportOfATarget_Refuses_ThatTargetOnly()
    {
        FuzzStatistics statistics = Nights(1, night => Sample("alpha", Day), night => Sample("beta", Day));
        IReadOnlySet<string> open = new HashSet<string>(StringComparer.Ordinal) { "beta/0123456789abcdef", "beta/fedcba9876543210" };

        FuzzGateReport report = FuzzGate.Evaluate("1.0.0", ["alpha", "beta"], statistics, open);

        Assert.IsFalse(report.Passed);
        Assert.IsTrue(report.Targets[0].Passed);
        Assert.AreEqual(2, report.Targets[1].OpenFindings);
        Assert.AreEqual("2 open finding(s)", Only(report.Targets[1].Problems));
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    [Requirement("FR-TST-503")]
    public void Evaluate_Markdown_NamesNoSignatureOfAFinding()
    {
        FuzzStatistics statistics = Nights(1, night => Sample("alpha", Day));
        IReadOnlySet<string> open = new HashSet<string>(StringComparer.Ordinal) { "alpha/0123456789abcdef" };

        string markdown = FuzzGate.Evaluate("1.0.0", ["alpha"], statistics, open).ToMarkdown();

        Assert.DoesNotContain("0123456789abcdef", markdown, StringComparison.Ordinal);
        StringAssert.Contains(markdown, "| alpha | 24.00 | 1 | 1 | 0 | 1 open finding(s) |", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Evaluate_OpenReportOfAnUnregisteredTarget_Refuses()
    {
        FuzzStatistics statistics = Nights(1, night => Sample("alpha", Day));
        IReadOnlySet<string> open = new HashSet<string>(StringComparer.Ordinal) { "removed/0123456789abcdef" };

        FuzzGateReport report = FuzzGate.Evaluate("1.0.0", ["alpha"], statistics, open);

        Assert.IsFalse(report.Passed);
        Assert.IsTrue(report.Targets[0].Passed);
        Assert.AreEqual("1 open finding(s) of the target 'removed', which is not registered.", Only(report.Problems));
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Evaluate_FindingInTheLastRun_Refuses_UntilACleanNightFollows()
    {
        // The report may be closed already, but the fix is only shown to hold by a night in which the target ran clean.
        FuzzStatistics statistics = Nights(1, night => Sample("alpha", Day, findings: 2));

        FuzzGateReport refused = FuzzGate.Evaluate("1.0.0", ["alpha"], statistics, s_noReports);

        Assert.IsFalse(refused.Passed);
        Assert.AreEqual(2, refused.Targets[0].LatestRunFindings);
        Assert.AreEqual("2 finding(s) in the last run", Only(refused.Targets[0].Problems));

        AddNights(statistics, 1, 1, night => Sample("alpha", 3600));
        FuzzGateReport passed = FuzzGate.Evaluate("1.0.0", ["alpha"], statistics, s_noReports);

        Assert.IsTrue(passed.Passed, passed.ToMarkdown());
        Assert.AreEqual(0, passed.Targets[0].LatestRunFindings);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Evaluate_NoRegisteredTarget_Refuses()
    {
        FuzzGateReport report = FuzzGate.Evaluate("1.0.0", [], Nights(1, night => Sample("alpha", Day)), s_noReports);

        Assert.IsFalse(report.Passed);
        Assert.HasCount(1, report.Problems);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Evaluate_DamagedStatistics_Refuses()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText(FuzzStatistics.FileName, "{ not json");
        var statistics = FuzzStatistics.Load(temp.Path);
        Assert.IsTrue(statistics.WasDamaged);

        FuzzGateReport report = FuzzGate.Evaluate("1.0.0", ["alpha"], statistics, s_noReports);

        Assert.IsFalse(report.Passed);
        Assert.IsTrue(report.Problems.Any(static problem => problem.Contains("could not be read", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Evaluate_NotAVersion_Throws()
    {
        _ = Assert.ThrowsExactly<FormatException>(() => FuzzGate.Evaluate("next", ["alpha"], new FuzzStatistics(), s_noReports));
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Evaluate_DuplicateRegisteredNames_CountOnce()
    {
        FuzzStatistics statistics = Nights(1, night => Sample("alpha", Day));

        FuzzGateReport report = FuzzGate.Evaluate("1.0.0", ["alpha", "alpha"], statistics, s_noReports);

        Assert.HasCount(1, report.Targets);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void RequiredHours_Is24()
    {
        Assert.AreEqual(24, (int)FuzzGate.Required.TotalHours);
        Assert.AreEqual(TimeSpan.FromSeconds(86_400), FuzzGate.Required);
    }

    private static string Only(IReadOnlyList<string> list)
    {
        Assert.HasCount(1, list);
        return list[0];
    }

    private static FuzzTargetSample Sample(string target, double seconds, int findings = 0)
    {
        return new FuzzTargetSample(target, seconds, (long)seconds * 100, 100, 3, 10, findings, 0, null);
    }

    // The statistics of nights: each night one run with the samples that the delegates give; a sample with 0 seconds is left out of the run.
    private static FuzzStatistics Nights(int nights, params Func<int, FuzzTargetSample>[] samples)
    {
        var statistics = new FuzzStatistics();
        AddNights(statistics, nights, 0, samples);
        return statistics;
    }

    private static void AddNights(FuzzStatistics statistics, int nights, int firstNight, params Func<int, FuzzTargetSample>[] samples)
    {
        for (int night = firstNight; night < firstNight + nights; night++)
        {
            DateTimeOffset finished = s_start.AddDays(night);
            FuzzTargetSample[] targets = [.. samples.Select(sample => sample(night)).Where(static sample => sample.Seconds > 0)];
            _ = statistics.Add(new FuzzRunStatistics(finished.AddHours(-4), finished, night, "engine", "1.0", false, targets));
        }
    }
}
