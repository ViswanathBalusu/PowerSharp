// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Tests;

/// <summary>T36.03.05: regressions, new passes and known issues over synthetic histories.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-TST-094")]
[Requirement("FR-TST-095")]
[Requirement("SR-TST-004")]
public sealed class ResultHistoryTests
{
    private const string Harness = "roundtrip-pptx";

    private static readonly KnownIssueList s_none = new("M1", []);

    [TestMethod]
    public void Record_SecondRun_ReportsRegressionsAndNewPasses()
    {
        using var store = new TestTempDirectory();
        ResultHistory history = new(store.Path);
        HistoryVerdict first = history.Record(Harness, "1", [Pass("a"), Fail("b")], s_none);

        HistoryVerdict second = history.Record(Harness, "2", [Fail("a"), Pass("b")], s_none);

        Assert.AreEqual("b", string.Join(',', first.Failures));
        Assert.IsEmpty(first.Regressions);
        Assert.AreEqual("a", string.Join(',', second.Regressions));
        Assert.AreEqual("b", string.Join(',', second.NewPasses));
        Assert.IsFalse(second.IsSuccess);
        Assert.IsTrue(File.Exists(Path.Combine(store.Path, Harness, "2.json")));
    }

    [TestMethod]
    public void Record_FileNotRunOrNotSupported_KeepsWhatItWas()
    {
        using var store = new TestTempDirectory();
        ResultHistory history = new(store.Path);
        history.Record(Harness, "1", [Pass("a"), Pass("b")], s_none);
        history.Record(Harness, "2", [Result("a", RoundTripOutcome.Skipped), Result("b", RoundTripOutcome.NotSupported)], s_none);

        HistoryVerdict third = history.Record(Harness, "3", [Fail("a"), Result("b", RoundTripOutcome.NotSupported)], s_none);

        Assert.AreEqual("a,b", string.Join(',', third.Regressions));
    }

    [TestMethod]
    public void Record_KnownIssue_SuppressesOnlyMatchingFailures()
    {
        using var store = new TestTempDirectory();
        ResultHistory history = new(store.Path);
        history.Record(Harness, "1", [Pass("a")], s_none);
        KnownIssueList known = new("M1", [new("a", Harness, null, "PSH-RT-004 p.xml AttributeValue /p:sld@x", "issue-1", "M1")]);

        HistoryVerdict matching = history.Record(Harness, "2", [Fail("a")], known);
        HistoryVerdict other = history.Record(Harness, "3", [Fail("a", "/p:sld@y")], known);

        Assert.IsTrue(matching.IsSuccess);
        Assert.AreEqual("a", string.Join(',', matching.KnownFailures));
        Assert.AreEqual("a", string.Join(',', other.Failures));
    }

    [TestMethod]
    public void Record_ExpiredEntry_FailsTheRunEvenWhenTheFilePasses()
    {
        using var store = new TestTempDirectory();
        KnownIssueList known = new("M2", [new("a", Harness, "PSH-RT-004", null, "issue-1", "M1")]);
        ResultHistory history = new(store.Path);

        HistoryVerdict failing = history.Record(Harness, "1", [Fail("a")], known);
        HistoryVerdict passing = history.Record(Harness, "2", [Pass("a")], known);

        Assert.AreEqual("a", string.Join(',', failing.Failures));
        Assert.HasCount(1, passing.Expired);
        Assert.IsFalse(passing.IsSuccess);
    }

    [TestMethod]
    public void Load_ListOfTheRepository_HasNoExpiredEntry()
    {
        var known = KnownIssueList.Load(PowerSharp.Testing.Corpus.Corpus.Default.RepositoryRoot);

        Assert.IsEmpty(known.Expired(Harness));
    }

    [TestMethod]
    public void Parse_EntryWithoutRuleAndSignature_Throws()
    {
        const string Json = """{"currentMilestone":"M0","issues":[{"id":"a","harness":"h","issue":"i","expires":"M1"}]}""";

        Assert.Throws<FormatException>(() => KnownIssueList.Parse(Json));
    }

    private static RoundTripFileResult Result(string id, RoundTripOutcome outcome, params RoundTripFinding[] failures)
    {
        return new RoundTripFileResult(id, outcome, failures, [], new Dictionary<string, int>(), IsTruncated: false, SkipReason: null);
    }

    private static RoundTripFileResult Pass(string id)
    {
        return Result(id, RoundTripOutcome.Passed);
    }

    private static RoundTripFileResult Fail(string id, string path = "/p:sld@x")
    {
        return Result(id, RoundTripOutcome.Failed, new RoundTripFinding("PSH-RT-004", "p.xml", path, "AttributeValue", "1", "2", null));
    }
}
