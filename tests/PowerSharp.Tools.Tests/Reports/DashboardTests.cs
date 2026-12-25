using System.Globalization;
using System.Text;
using PowerSharp.Reports;
using PowerSharp.Testing;
using PowerSharp.Testing.Reporting;

namespace PowerSharp.Tools.Tests.Reports;

/// <summary>Tests of the nightly dashboard (T36.18.03, FR-TST-482, FR-TST-483): the readers, the aggregation and the regression rules.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DashboardTests
{
    private static readonly DashboardOptions s_options = new("Nightly dashboard", "77", "abc123", "https://example.test/runs/77", DashboardOptions.DefaultMaxListed);

    private static string Fixture(params string[] parts)
    {
        return Path.Combine([AppContext.BaseDirectory, "Fixtures", "Dashboard", .. parts]);
    }

    private static CorpusManifestIndex Manifests()
    {
        return HarnessReader.ReadManifests([Fixture("manifest")]);
    }

    private static IReadOnlyList<HarnessRun> Harnesses()
    {
        return HarnessReader.ReadAll([Fixture("sarif")], Manifests(), 50);
    }

    private static Dashboard Build(PreviousDashboard? previous = null, bool coverage = true)
    {
        return Dashboard.Create(
            s_options,
            OutcomesReader.ReadAll([Fixture("outcomes")]),
            Harnesses(),
            coverage ? CoverageReader.Read(Fixture("coverage", "gate.json")) : null,
            previous ?? PreviousDashboard.Empty);
    }

    private static string WriteOutcomes(TestTempDirectory temp, string leg, int passed, int flaky)
    {
        StringBuilder json = new();
        json.Append("{\"schema\":\"powersharp-test-outcomes/1\",\"run\":{\"attempts\":2},\"summary\":{\"total\":")
            .Append((passed + flaky).ToString(CultureInfo.InvariantCulture)).Append(",\"passed\":").Append(passed.ToString(CultureInfo.InvariantCulture))
            .Append(",\"failed\":0,\"flaky\":").Append(flaky.ToString(CultureInfo.InvariantCulture)).Append(",\"skipped\":0},\"tests\":[");
        for (int i = 0; i < flaky; i++)
        {
            json.Append(i == 0 ? string.Empty : ",").Append("{\"suite\":\"S\",\"test\":\"S.T.Flaky").Append(i.ToString(CultureInfo.InvariantCulture)).Append("\",\"outcome\":\"flaky\",\"attempts\":[\"failed\",\"passed\"]}");
        }

        json.Append("]}");
        return temp.WriteAllText(Path.Combine("results", "test-results-" + leg, "outcomes.json"), json.ToString());
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void OutcomesReader_TwoLegs_CountsLegsSuitesAndProblems()
    {
        TestResults results = OutcomesReader.ReadAll([Fixture("outcomes")]);

        Assert.AreEqual("linux-musl-x64,win-x86", string.Join(',', results.Legs.Select(l => l.Leg)));
        TestLeg windows = results.Legs.Single(l => l.Leg == "win-x86");
        Assert.AreEqual(7, windows.Total);
        Assert.AreEqual(4, windows.Passed);
        Assert.AreEqual(1, windows.Failed);
        Assert.AreEqual(1, windows.Flaky);
        Assert.AreEqual(1, windows.Skipped);
        Assert.AreEqual(9, windows.Executions, "seven tests plus one retry of the failed and one of the flaky test");
        Assert.AreEqual("77", windows.RunId);
        Assert.AreEqual("abc123", windows.Commit);
        Assert.IsFalse(windows.PassedOmitted);

        SuiteRow eng = results.Suites.Single(s => s.Leg == "win-x86" && s.Suite == "PowerSharp.Eng.Tests");
        Assert.AreEqual(4, eng.Total);
        Assert.AreEqual(2, eng.Passed);
        Assert.AreEqual(1, eng.Failed);
        Assert.AreEqual(1, eng.Flaky);

        Assert.AreEqual(2, results.Problems.Count);
        Assert.AreEqual("failed", results.Problems.Single(p => p.Test.EndsWith("Restore_LockedMode_Works", StringComparison.Ordinal)).Outcome);
        Assert.AreEqual("flaky", results.Problems.Single(p => p.Test.EndsWith("Lint_Repository_IsClean", StringComparison.Ordinal)).Outcome);
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void OutcomesReader_PassedTestsOmitted_FlagsTheLeg()
    {
        using TestTempDirectory temp = new();
        string file = temp.WriteAllText(
            Path.Combine("test-results-linux-x64", "outcomes.json"),
            """{"schema":"powersharp-test-outcomes/1","run":{"attempts":1},"summary":{"total":50,"passed":50,"failed":0,"flaky":0,"skipped":0},"tests":[]}""");

        TestResults results = OutcomesReader.ReadAll([file]);

        Assert.IsTrue(results.Legs[0].PassedOmitted);
        Assert.AreEqual("linux-x64", results.Legs[0].Leg);
        Assert.AreEqual(50, results.Legs[0].Executions);
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void OutcomesReader_OtherSchema_IsRejected()
    {
        using TestTempDirectory temp = new();
        string file = temp.WriteAllText("outcomes.json", """{"schema":"something-else/1"}""");

        DashboardInputException ex = Assert.ThrowsExactly<DashboardInputException>(() => OutcomesReader.ReadAll([file]));

        StringAssert.Contains(ex.Message, "powersharp-test-outcomes/1");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void OutcomesReader_MissingPath_IsRejected()
    {
        Assert.ThrowsExactly<DashboardInputException>(() => OutcomesReader.ReadAll([Fixture("outcomes", "nowhere")]));
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void HarnessReader_RoundTripLog_GivesPassRateRulesAndCounts()
    {
        HarnessRun run = Harnesses().Single(h => h.Harness == "powersharp-roundtrip");

        Assert.AreEqual(HarnessKind.Corpus, run.Kind);
        Assert.AreEqual("m1-roundtrip", run.Subset);
        Assert.AreEqual("3", run.SubsetVersion);
        Assert.AreEqual(2, run.Errors);
        Assert.AreEqual(1, run.Warnings);
        Assert.AreEqual(2, run.FailingFiles, "the warning on slide2 is in a file that already has an error");
        Assert.AreEqual(90.0, run.PassRate);
        Assert.AreEqual("team-authored/alpha,vendor-private/quarterly-deck", string.Join(',', run.FailingCorpusIds));
        Assert.AreEqual("PSH-RT-004,PSH-RT-005", string.Join(',', run.Rules.Select(r => r.RuleId)));
        Assert.AreEqual(2, run.Rules.Single(r => r.RuleId == "PSH-RT-004").Count);
        Assert.AreEqual("XmlDifference", run.Rules.Single(r => r.RuleId == "PSH-RT-004").RuleName);
        Assert.AreEqual(20.0, run.Counts["files"]);
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void HarnessReader_VisualLog_GivesTheDistributionOfEachMetric()
    {
        HarnessRun run = Harnesses().Single(h => h.Harness == "powersharp-visual");

        Assert.AreEqual(HarnessKind.Visual, run.Kind);
        Assert.AreEqual(92.5, run.PassRate);
        MetricDistribution ssim = run.Metrics.Single(m => m.Name == "ssim");
        Assert.AreEqual(3, ssim.Count);
        Assert.AreEqual(0.91, ssim.Min);
        Assert.AreEqual(0.95, ssim.Median);
        Assert.AreEqual(0.943333, ssim.Mean, 0.000001);
        Assert.AreEqual(0.97, ssim.Max);
        MetricDistribution share = run.Metrics.Single(m => m.Name == "pixelShare");
        Assert.AreEqual(0.02, share.Median);
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void HarnessReader_EvenNumberOfValues_TakesTheMeanOfTheMiddleTwo()
    {
        using TestTempDirectory temp = new();
        string file = temp.WriteAllText("even.sarif", """
            {"version":"2.1.0","runs":[{"tool":{"driver":{"name":"powersharp-parity"}},"results":[
              {"ruleId":"PSH-PA-003","level":"error","locations":[{"physicalLocation":{"artifactLocation":{"uri":"corpus://a/b"}}}],"properties":{"ssim":0.2}},
              {"ruleId":"PSH-PA-003","level":"error","locations":[{"physicalLocation":{"artifactLocation":{"uri":"corpus://a/c"}}}],"properties":{"ssim":0.4}}]}]}
            """);

        HarnessRun run = HarnessReader.ReadAll([file], CorpusManifestIndex.Empty, 10).Single();

        Assert.AreEqual(HarnessKind.Visual, run.Kind);
        Assert.AreEqual(0.3, run.Metrics.Single().Median, 0.0000001);
        Assert.IsNull(run.PassRate, "the log does not record how many files the subset has");
        Assert.AreEqual(HarnessReader.SubsetNotRecorded, run.Subset);
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void HarnessReader_LogFromTheHarnessSarifWriter_IsUnderstood()
    {
        SarifRunBuilder builder = HarnessRules.Create(HarnessRules.RoundTripHarness, "1.0")
            .WithInvocation(new HarnessInvocation("m1-roundtrip", new Dictionary<string, string> { ["PowerSharp"] = "0.1.0" }, "3"));
        builder.AddFinding(new HarnessFinding("PSH-RT-004", "XML differs", "m365-0001", "ppt/slides/slide1.xml", Metrics: new Dictionary<string, double> { ["differences"] = 4 }));
        builder.AddFinding(new HarnessFinding("PSH-RT-007", "Known issue expired", "m365-0002"));
        using TestTempDirectory temp = new();
        SarifLog.Create(builder.Build()).WriteTo(temp.GetPath("logs", "roundtrip.sarif"));
        temp.WriteAllText(Path.Combine("manifest", "m365.json"), """{"entries":[{"id":"m365-0001","redistributable":true},{"id":"m365-0002","redistributable":false}]}""");

        HarnessRun run = HarnessReader.ReadAll([temp.GetPath("logs")], HarnessReader.ReadManifests([temp.GetPath("manifest")]), 10).Single();

        Assert.AreEqual("powersharp-roundtrip", run.Harness);
        Assert.AreEqual("m1-roundtrip", run.Subset);
        Assert.AreEqual("3", run.SubsetVersion);
        Assert.IsTrue(run.ExecutionSuccessful);
        Assert.AreEqual(2, run.Errors);
        Assert.AreEqual(2, run.FailingFiles);
        Assert.AreEqual("PSH-RT-004 XmlDifference,PSH-RT-007 KnownIssueExpired", string.Join(',', run.Rules.Select(r => r.RuleId + " " + r.RuleName)), "the rule names come from the rule table of the log");
        Assert.AreEqual(4.0, run.Metrics.Single(m => m.Name == "differences").Max);
        FindingRow shown = run.Findings.Single(f => f.CorpusId == "m365-0001");
        Assert.AreEqual("ppt/slides/slide1.xml", shown.Part);
        Assert.AreEqual("XML differs", shown.Message);
        FindingRow hidden = run.Findings.Single(f => f.CorpusId == "m365-0002");
        Assert.IsNull(hidden.Part);
        Assert.IsNull(hidden.Message);
    }

    [TestMethod]
    [Requirement("FR-TST-096")]
    [Requirement("FR-TST-482")]
    public void AcceptedLossesOfOtherFormats_AreSummedByRuleAndShown()
    {
        static HarnessFinding Loss(string rule, string file, double differences)
        {
            return new HarnessFinding(rule, "Lost", file, Metrics: new Dictionary<string, double> { ["acceptedDifferences"] = differences });
        }

        SarifRunBuilder builder = new SarifRunBuilder(
            "powersharp-crossformat",
            [.. HarnessRules.RoundTrip, new HarnessRule("NR-22-02", "AcceptedLoss", "A glow | is lost", SarifLevel.Note, "FR-TST-096"), new HarnessRule("NR-22-05", "AcceptedLoss", "Tags are lost", SarifLevel.Note, "FR-TST-096")])
            .WithInvocation(new HarnessInvocation("pptx-ppt-pptx", new Dictionary<string, string>()) { Counts = new Dictionary<string, double> { ["files"] = 4 } })
            .AddFinding(Loss("NR-22-02", "a", 3))
            .AddFinding(Loss("NR-22-02", "b", 2))
            .AddFinding(Loss("NR-22-05", "b", 1))
            .AddFinding(new HarnessFinding("PSH-RT-004", "XML differs", "b"));
        using TestTempDirectory temp = new();
        SarifLog.Create(builder.Build()).WriteTo(temp.GetPath("logs", "crossformat.sarif"));

        IReadOnlyList<HarnessRun> runs = HarnessReader.ReadAll([temp.GetPath("logs")], CorpusManifestIndex.Empty, 10);
        HarnessRun run = runs.Single();
        var dashboard = Dashboard.Create(s_options, OutcomesReader.ReadAll([Fixture("outcomes")]), runs, null, PreviousDashboard.Empty);

        Assert.AreEqual(75.0, run.PassRate);
        Assert.AreEqual("NR-22-02 A glow | is lost 2 5; NR-22-05 Tags are lost 1 1", string.Join("; ", run.AcceptedLosses.Select(static loss => $"{loss.RuleId} {loss.Description} {loss.Files} {loss.Differences}")));
        Assert.AreEqual("PSH-RT-004", run.Findings.Single().RuleId, "a loss that a rule accepts is no finding");
        Assert.IsEmpty(run.Metrics);
        StringAssert.Contains(DashboardRender.RenderMarkdown(dashboard), "| powersharp-crossformat | pptx-ppt-pptx | NR-22-05 | Tags are lost | 1 | 1 |");
        StringAssert.Contains(DashboardRender.RenderHtml(dashboard), "<td>NR-22-02</td><td>A glow | is lost</td><td class=\"n\">2</td><td class=\"n\">5</td>");
        StringAssert.Contains(DashboardJson.Render(dashboard), "\"acceptedLosses\"");
    }

    [TestMethod]
    [Requirement("FR-TST-483")]
    public void HarnessReader_NonRedistributableFile_KeepsTheIdOnly()
    {
        HarnessRun run = Harnesses().Single(h => h.Harness == "powersharp-roundtrip");

        FindingRow open = run.Findings.Single(f => f.RuleId == "PSH-RT-004" && f.Level == "error");
        Assert.AreEqual("team-authored/alpha", open.CorpusId);
        Assert.AreEqual("ppt/slides/slide1.xml", open.Part);
        Assert.AreEqual("XML differs below p:sld.", open.Message, "only the first line of a message is kept");

        FindingRow closed = run.Findings.Single(f => f.RuleId == "PSH-RT-005");
        Assert.AreEqual("vendor-private/quarterly-deck", closed.CorpusId);
        Assert.IsNull(closed.Part);
        Assert.IsNull(closed.Message);
    }

    [TestMethod]
    [Requirement("FR-TST-483")]
    public void HarnessReader_WithoutManifest_NoFileIsShownBeyondItsId()
    {
        IReadOnlyList<HarnessRun> runs = HarnessReader.ReadAll([Fixture("sarif")], CorpusManifestIndex.Empty, 50);

        Assert.IsTrue(runs.SelectMany(r => r.Findings).All(f => f.Part is null && f.Message is null));
    }

    [TestMethod]
    [Requirement("FR-TST-483")]
    [DataRow("corpus://m365-0001", "m365-0001", null)]
    [DataRow("corpus://m365-0001/ppt/slides/slide1.xml", "m365-0001", "ppt/slides/slide1.xml")]
    [DataRow("corpus://a%20b/ppt/slides/slide%201.xml", "a b", "ppt/slides/slide 1.xml")]
    [DataRow("corpus://team-authored%2Falpha/ppt/slides/slide1.xml", "team-authored/alpha", "ppt/slides/slide1.xml")]
    [DataRow("corpus://team-authored/alpha/ppt/slides/slide1.xml", "team-authored/alpha", "ppt/slides/slide1.xml")]
    [DataRow("corpus://team-authored/alpha", "team-authored/alpha", null)]
    public void ParseCorpusUri_CorpusReference_SplitsIdAndPart(string uri, string id, string? part)
    {
        (string Id, string? Part)? parsed = HarnessReader.ParseCorpusUri(uri, new HashSet<string> { "team-authored/alpha" });

        Assert.IsNotNull(parsed);
        Assert.AreEqual(id, parsed.Value.Id);
        Assert.AreEqual(part, parsed.Value.Part);
    }

    [TestMethod]
    [Requirement("FR-TST-483")]
    public void ParseCorpusUri_ManifestIdWithoutManifest_TakesTheFirstSegmentAsTheId()
    {
        (string Id, string? Part)? parsed = HarnessReader.ParseCorpusUri("corpus://team-authored/alpha/ppt/slides/slide1.xml");

        Assert.AreEqual("team-authored", parsed!.Value.Id);
        Assert.AreEqual("alpha/ppt/slides/slide1.xml", parsed.Value.Part);
    }

    [TestMethod]
    [Requirement("FR-TST-483")]
    [DataRow("file:///C:/corpus/secret.pptx")]
    [DataRow("https://example.test/secret.pptx")]
    [DataRow("secret.pptx")]
    [DataRow("corpus://")]
    [DataRow("corpus:///x")]
    [DataRow(null)]
    public void ParseCorpusUri_AnyOtherLocation_IsNotAReference(string? uri)
    {
        Assert.IsNull(HarnessReader.ParseCorpusUri(uri));
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Dashboard_FlakyRate_IsFlakyTestsOverExecutions()
    {
        Dashboard dashboard = Build();

        Assert.AreEqual(1, dashboard.FlakyTests);
        Assert.AreEqual(14, dashboard.Executions);
        Assert.AreEqual(1.0 / 14, dashboard.FlakyRate, 0.0000001);
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Regressions_FailedTests_OneIssuePerSuiteWithAStableTitle()
    {
        Dashboard dashboard = Build();

        Regression regression = dashboard.Regressions.Single(r => r.Key == "tests:PowerSharp.Eng.Tests");
        Assert.AreEqual("Nightly regression: failing tests in PowerSharp.Eng.Tests", regression.Title);
        string body = string.Join('\n', regression.Lines);
        StringAssert.Contains(body, "BuildTests.Restore\\_LockedMode\\_Works");
        StringAssert.Contains(body, "| new |");
        Assert.IsFalse(body.Contains("Lint", StringComparison.Ordinal), "a flaky test is not a failed test");
        Assert.IsFalse(dashboard.Regressions.Any(r => r.Key == "tests:PowerSharp.Text.Tests"), "the suite has no failed test");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Regressions_TestThatFailedTheNightBefore_IsStillFailing()
    {
        PreviousDashboard previous = new(
            new HashSet<string>(StringComparer.Ordinal) { "PowerSharp.Eng.Tests|PowerSharp.Eng.Tests.BuildTests.Restore_LockedMode_Works" },
            new Dictionary<string, double>(StringComparer.Ordinal),
            new Dictionary<string, double>(StringComparer.Ordinal));

        Dashboard dashboard = Build(previous);

        StringAssert.Contains(string.Join('\n', dashboard.Regressions.Single(r => r.Key == "tests:PowerSharp.Eng.Tests").Lines), "| still failing |");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    [Requirement("NFR-TST-003")]
    public void Regressions_FlakyRateAboveTheLimit_OpensTheFlakyRateIssue()
    {
        Dashboard dashboard = Build();

        Regression regression = dashboard.Regressions.Single(r => r.Key == "flaky-rate");
        Assert.AreEqual("Nightly regression: flaky rate above 0.1%", regression.Title);
        StringAssert.Contains(string.Join('\n', regression.Lines), "7.143%");
    }

    [TestMethod]
    [Requirement("NFR-TST-003")]
    public void Regressions_FlakyRateBelowTheLimit_OpensNoIssue()
    {
        using TestTempDirectory temp = new();
        WriteOutcomes(temp, "linux-x64", passed: 2999, flaky: 1);

        var dashboard = Dashboard.Create(
            s_options,
            OutcomesReader.ReadAll([temp.GetPath("results")]),
            [],
            null,
            PreviousDashboard.Empty);

        Assert.AreEqual(1.0 / 3001, dashboard.FlakyRate, 0.0000001);
        Assert.AreEqual(0, dashboard.Regressions.Count, "one flaky test in 3001 executions is 0.033%");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Regressions_FailedCoverageGate_OpensTheCoverageIssue()
    {
        Dashboard dashboard = Build();

        Regression regression = dashboard.Regressions.Single(r => r.Key == "coverage");
        Assert.AreEqual("Nightly regression: code coverage", regression.Title);
        StringAssert.Contains(string.Join('\n', regression.Lines), "line coverage fell from 82.00% to 80.00%");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Regressions_CoverageFellSincePreviousNight_IsListed()
    {
        PreviousDashboard previous = new(
            new HashSet<string>(StringComparer.Ordinal),
            new Dictionary<string, double>(StringComparer.Ordinal),
            new Dictionary<string, double>(StringComparer.Ordinal) { ["PowerSharp.Primitives"] = 93.0, ["PowerSharp.Text"] = 80.2 });

        Dashboard dashboard = Build(previous);

        string body = string.Join('\n', dashboard.Regressions.Single(r => r.Key == "coverage").Lines);
        StringAssert.Contains(body, "PowerSharp.Primitives: line coverage fell from 93.00% to 92.00% since the previous night (1.00 points; at most 0.5 are allowed)");
        Assert.IsFalse(body.Contains("80.20%", StringComparison.Ordinal), "a drop of 0.2 points is allowed");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Regressions_PassRateFell_OpensAnIssueWithCorpusIdsOnly()
    {
        PreviousDashboard previous = new(
            new HashSet<string>(StringComparer.Ordinal),
            new Dictionary<string, double>(StringComparer.Ordinal) { ["powersharp-roundtrip/m1-roundtrip"] = 100.0, ["powersharp-visual/m1-visual"] = 92.5 },
            new Dictionary<string, double>(StringComparer.Ordinal));

        Dashboard dashboard = Build(previous);

        Regression regression = dashboard.Regressions.Single(r => r.Key == "harness:powersharp-roundtrip/m1-roundtrip");
        Assert.AreEqual("Nightly regression: powersharp-roundtrip pass rate on m1-roundtrip", regression.Title);
        string body = string.Join('\n', regression.Lines);
        StringAssert.Contains(body, "fell from 100.00% to 90.00%");
        StringAssert.Contains(body, "`corpus://team-authored%2Falpha`");
        StringAssert.Contains(body, "`corpus://vendor-private%2Fquarterly-deck`");
        Assert.IsFalse(dashboard.Regressions.Any(r => r.Key.StartsWith("harness:powersharp-visual", StringComparison.Ordinal)), "the visual pass rate did not change");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Regressions_PassRateRoseOrIsNew_OpensNoIssue()
    {
        PreviousDashboard previous = new(
            new HashSet<string>(StringComparer.Ordinal),
            new Dictionary<string, double>(StringComparer.Ordinal) { ["powersharp-roundtrip/m1-roundtrip"] = 85.0 },
            new Dictionary<string, double>(StringComparer.Ordinal));

        Dashboard dashboard = Build(previous);

        Assert.IsFalse(dashboard.Regressions.Any(r => r.Key.StartsWith("harness", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Regressions_HarnessThatDidNotComplete_OpensAnIssue()
    {
        using TestTempDirectory temp = new();
        string file = temp.WriteAllText("run.sarif", """
            {"version":"2.1.0","runs":[{"tool":{"driver":{"name":"powersharp-schema"}},
              "invocations":[{"executionSuccessful":false,"properties":{"subset":{"name":"m1-schema"}}}],"results":[]}]}
            """);

        var dashboard = Dashboard.Create(s_options, OutcomesReader.ReadAll([]), HarnessReader.ReadAll([file], CorpusManifestIndex.Empty, 10), null, PreviousDashboard.Empty);

        Regression regression = dashboard.Regressions.Single();
        Assert.AreEqual("Nightly regression: powersharp-schema did not complete on m1-schema", regression.Title);
    }

    [TestMethod]
    [Requirement("FR-TST-503")]
    public void Regressions_FuzzFindings_NeverOpenAPublicIssue()
    {
        Dashboard dashboard = Build();

        HarnessRun fuzz = dashboard.Harnesses.Single(h => h.Kind == HarnessKind.Fuzz);
        Assert.AreEqual(1, fuzz.Errors);
        Assert.AreEqual(1, dashboard.FuzzFindings);
        Assert.IsFalse(dashboard.Regressions.Any(r => r.Key.Contains("fuzz", StringComparison.OrdinalIgnoreCase) || r.Title.Contains("fuzz", StringComparison.OrdinalIgnoreCase)));
        Assert.IsFalse(dashboard.Regressions.Any(r => string.Join('\n', r.Lines).Contains("zip-bomb", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Regressions_NothingWrong_ListsNone()
    {
        using TestTempDirectory temp = new();
        WriteOutcomes(temp, "linux-x64", passed: 10, flaky: 0);

        var dashboard = Dashboard.Create(s_options, OutcomesReader.ReadAll([temp.GetPath("results")]), [], null, PreviousDashboard.Empty);

        Assert.AreEqual(0, dashboard.Regressions.Count);
        StringAssert.Contains(DashboardRender.RenderHtml(dashboard), "No regressions.");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    [DataRow("tests:PowerSharp.Eng.Tests", "issues/tests_PowerSharp.Eng.Tests.md")]
    [DataRow("harness:powersharp-roundtrip/m1-roundtrip", "issues/harness_powersharp-roundtrip_m1-roundtrip.md")]
    [DataRow("../evil", "issues/.._evil.md")]
    public void IssueFileName_AnyKey_StaysInsideTheIssuesFolder(string key, string expected)
    {
        Assert.AreEqual(expected, DashboardRender.IssueFileName(key));
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void RenderIssueBody_Regression_CarriesTheMarkerTheRunAndNoTestMessage()
    {
        Dashboard dashboard = Build();
        Regression regression = dashboard.Regressions.Single(r => r.Key == "tests:PowerSharp.Eng.Tests");

        string body = DashboardRender.RenderIssueBody(dashboard, regression);

        StringAssert.StartsWith(body, "<!-- powersharp-regression: tests:PowerSharp.Eng.Tests -->\n");
        StringAssert.Contains(body, "Nightly run: https://example.test/runs/77");
        StringAssert.Contains(body, "Commit: `abc123`");
        Assert.IsFalse(body.Contains("CONFIDENTIAL", StringComparison.Ordinal), "the failure message of a test may quote corpus content");
    }

    [TestMethod]
    [Requirement("FR-TST-483")]
    public void Outputs_NonRedistributableContent_IsNeverEmbedded()
    {
        PreviousDashboard previous = new(
            new HashSet<string>(StringComparer.Ordinal),
            new Dictionary<string, double>(StringComparer.Ordinal) { ["powersharp-roundtrip/m1-roundtrip"] = 100.0 },
            new Dictionary<string, double>(StringComparer.Ordinal) { ["PowerSharp.Text"] = 90.0 });
        Dashboard dashboard = Build(previous);
        using TestTempDirectory temp = new();
        DashboardRender.Write(dashboard, temp.GetPath("out"), null);

        string[] forbidden = ["CONFIDENTIAL-PAYLOAD-7F3A", "CONFIDENTIAL-SNIPPET-9C1D", "CONFIDENTIAL-CONTENTS-5B2E", "CONFIDENTIAL-TEST-MESSAGE-4D2C", "SECRET-STACK-SIGNATURE-0A1B", "OPEN-SNIPPET", "image1.png", "zip-bomb"];
        foreach (string file in Directory.EnumerateFiles(temp.GetPath("out"), "*", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(file);
            foreach (string word in forbidden)
            {
                Assert.IsFalse(text.Contains(word, StringComparison.Ordinal), $"{Path.GetFileName(file)} contains '{word}'");
            }
        }

        string html = File.ReadAllText(temp.GetPath("out", "index.html"));
        StringAssert.Contains(html, "corpus://vendor-private%2Fquarterly-deck", "the file is referenced by its ID");
        Assert.IsFalse(html.Contains("corpus://vendor-private%2Fquarterly-deck/", StringComparison.Ordinal), "without a part");
        StringAssert.Contains(html, "corpus://team-authored%2Falpha/ppt/slides/slide1.xml", "a redistributable file shows its part");
        StringAssert.Contains(html, "XML differs below p:sld.");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Render_Dashboard_HoldsEverySectionOfTheRequirement()
    {
        string html = DashboardRender.RenderHtml(Build());

        StringAssert.Contains(html, "<h2>Test results</h2>");
        StringAssert.Contains(html, "<h2>Corpus subsets</h2>");
        StringAssert.Contains(html, "<h2>Visual and parity metrics</h2>");
        StringAssert.Contains(html, "<h2>Fuzzing</h2>");
        StringAssert.Contains(html, "<h2>Coverage</h2>");
        StringAssert.Contains(html, "Flaky rate: 7.143%");
        StringAssert.Contains(html, "90.00%");
        StringAssert.Contains(html, "corpusSize 3400, executions 1200000");
        StringAssert.Contains(html, "handled through the private reporting process");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Render_TestNamesWithMarkup_AreEscaped()
    {
        using TestTempDirectory temp = new();
        temp.WriteAllText(
            Path.Combine("results", "test-results-x", "outcomes.json"),
            """{"schema":"powersharp-test-outcomes/1","run":{"attempts":2},"summary":{"total":1,"passed":0,"failed":1,"flaky":0,"skipped":0},"tests":[{"suite":"S<b>","test":"S.T.<script>alert(1)</script>","outcome":"failed","attempts":["failed","failed"]}]}""");

        var dashboard = Dashboard.Create(s_options, OutcomesReader.ReadAll([temp.GetPath("results")]), [], null, PreviousDashboard.Empty);
        string html = DashboardRender.RenderHtml(dashboard);
        string markdown = DashboardRender.RenderMarkdown(dashboard);

        Assert.IsFalse(html.Contains("<script>", StringComparison.Ordinal));
        StringAssert.Contains(html, "&lt;script&gt;");
        Assert.IsFalse(markdown.Contains("<script>", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void DashboardJson_Render_IsReadBackAsThePreviousNight()
    {
        Dashboard dashboard = Build();
        using TestTempDirectory temp = new();
        string file = temp.WriteAllText("dashboard.json", DashboardJson.Render(dashboard));

        var previous = PreviousDashboard.Read(file);

        Assert.AreEqual("PowerSharp.Eng.Tests|PowerSharp.Eng.Tests.BuildTests.Restore_LockedMode_Works", string.Join(',', previous.FailedTests));
        Assert.AreEqual(90.0, previous.PassRates["powersharp-roundtrip/m1-roundtrip"]);
        Assert.AreEqual(80.0, previous.LinePercents["PowerSharp.Text"]);
        Assert.IsFalse(Build(previous).Regressions.Any(r => r.Key.StartsWith("harness:", StringComparison.Ordinal)), "the same night twice is no drop");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void PreviousDashboard_OtherFile_IsRejected()
    {
        using TestTempDirectory temp = new();
        string file = temp.WriteAllText("dashboard.json", """{"schema":"nope"}""");

        Assert.ThrowsExactly<DashboardInputException>(() => PreviousDashboard.Read(file));
        Assert.ThrowsExactly<DashboardInputException>(() => PreviousDashboard.Read(temp.GetPath("missing.json")));
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void CoverageReader_OtherFile_IsRejected()
    {
        using TestTempDirectory temp = new();
        string file = temp.WriteAllText("gate.json", """{"schema":"powersharp-requirement-coverage/1"}""");

        Assert.ThrowsExactly<DashboardInputException>(() => CoverageReader.Read(file));
    }
}
