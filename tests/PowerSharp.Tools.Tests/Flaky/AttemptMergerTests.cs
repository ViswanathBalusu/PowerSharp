using PowerSharp.Reports;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Flaky;

/// <summary>Tests of the classification of tests over the attempts of a run (T36.12.01, FR-TST-460, FR-TST-463).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AttemptMergerTests
{
    private static TrxResult Result(string method, TestOutcome outcome, string suite = "S", string className = "C", string? name = null, string? message = null)
    {
        return new TrxResult(suite, className, method, name ?? method, outcome, TimeSpan.FromMilliseconds(5), message, null);
    }

    private static TestRecord Merge(string method, params TestOutcome[] attempts)
    {
        IReadOnlyList<IReadOnlyList<TrxResult>> results = [.. attempts.Select(o => (IReadOnlyList<TrxResult>)[Result(method, o)])];
        return AttemptMerger.Merge(results).Single();
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Merge_FailedThenPassed_IsFlaky()
    {
        TestRecord record = Merge("T", TestOutcome.Failed, TestOutcome.Passed);

        Assert.AreEqual(TestOutcome.Flaky, record.Outcome);
        CollectionAssert.AreEqual(new[] { TestOutcome.Failed, TestOutcome.Passed }, record.Attempts.ToArray());
    }

    [TestMethod]
    [Requirement("FR-TST-463")]
    public void Merge_FailedTwice_IsFailed()
    {
        Assert.AreEqual(TestOutcome.Failed, Merge("T", TestOutcome.Failed, TestOutcome.Failed).Outcome);
    }

    [TestMethod]
    [Requirement("FR-TST-463")]
    public void Merge_FailedAndNotRetried_IsFailed()
    {
        IReadOnlyList<TrxResult> first = [Result("T", TestOutcome.Failed)];

        TestRecord record = AttemptMerger.Merge([first, []]).Single();

        Assert.AreEqual(TestOutcome.Failed, record.Outcome, "a retry that did not run the test never hides its failure");
        CollectionAssert.AreEqual(new[] { TestOutcome.Failed, TestOutcome.NotRun }, record.Attempts.ToArray());
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Merge_PassedAndSkippedFirstAttempt_KeepTheirOutcomeAndAreNotRetried()
    {
        TestRecord passed = Merge("P", TestOutcome.Passed, TestOutcome.Failed);
        TestRecord skipped = Merge("S", TestOutcome.Skipped);

        Assert.AreEqual(TestOutcome.Passed, passed.Outcome, "only the first attempt decides a test that passed");
        Assert.HasCount(1, passed.Attempts);
        Assert.AreEqual(TestOutcome.Skipped, skipped.Outcome);
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Merge_ThreeAttempts_AnyLaterPassMakesItFlaky()
    {
        Assert.AreEqual(TestOutcome.Flaky, Merge("T", TestOutcome.Failed, TestOutcome.Failed, TestOutcome.Passed).Outcome);
        Assert.AreEqual(TestOutcome.Failed, Merge("T", TestOutcome.Failed, TestOutcome.Failed, TestOutcome.Failed).Outcome);
    }

    [TestMethod]
    [Requirement("FR-TST-463")]
    public void Merge_DuplicateResultsOfOneTest_FailWhenEitherFailed()
    {
        IReadOnlyList<TrxResult> first = [Result("T", TestOutcome.Passed, message: null), Result("T", TestOutcome.Failed, message: "second copy")];

        TestRecord record = AttemptMerger.Merge([first]).Single();

        Assert.AreEqual(TestOutcome.Failed, record.Outcome);
        Assert.AreEqual("second copy", record.Message);
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Merge_SameTestNameInTwoSuites_ArePairedPerSuite()
    {
        IReadOnlyList<TrxResult> first = [Result("T", TestOutcome.Failed, suite: "A"), Result("T", TestOutcome.Failed, suite: "B")];
        IReadOnlyList<TrxResult> second = [Result("T", TestOutcome.Passed, suite: "A")];

        IReadOnlyList<TestRecord> records = AttemptMerger.Merge([first, second]);

        Assert.AreEqual(TestOutcome.Flaky, records.Single(r => r.Suite == "A").Outcome);
        Assert.AreEqual(TestOutcome.Failed, records.Single(r => r.Suite == "B").Outcome);
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Merge_DataRows_AreClassifiedByTheirDisplayName()
    {
        IReadOnlyList<TrxResult> first =
        [
            Result("M", TestOutcome.Failed, name: "M (1)"),
            Result("M", TestOutcome.Failed, name: "M (2)"),
            Result("M", TestOutcome.Passed, name: "M (3)"),
        ];
        IReadOnlyList<TrxResult> second =
        [
            Result("M", TestOutcome.Passed, name: "M (1)"),
            Result("M", TestOutcome.Failed, name: "M (2)"),
            Result("M", TestOutcome.Failed, name: "M (3)"),
        ];

        IReadOnlyList<TestRecord> records = AttemptMerger.Merge([first, second]);

        Assert.AreEqual(TestOutcome.Flaky, records.Single(r => r.Name == "M (1)").Outcome);
        Assert.AreEqual(TestOutcome.Failed, records.Single(r => r.Name == "M (2)").Outcome);
        Assert.AreEqual(TestOutcome.Passed, records.Single(r => r.Name == "M (3)").Outcome, "a row that passed first is not judged by the rerun of its method");
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Merge_Fixtures_RecordsAreOrderedBySuiteClassAndName()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Trx");

        IReadOnlyList<TestRecord> records = AttemptMerger.Merge([TrxReader.ReadAll([Path.Combine(root, "attempt1")]), TrxReader.ReadAll([Path.Combine(root, "attempt2")])]);

        Assert.HasCount(11, records);
        string[] keys = [.. records.Select(r => r.Suite + "|" + r.ClassName + "|" + r.Name)];
        string[] sorted = [.. keys.Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(sorted, keys);
        Assert.AreEqual(TestOutcome.Flaky, records.Single(r => r.Name == "Flaky_Timing").Outcome);
        Assert.AreEqual("Assert.AreEqual failed. Expected:<1>. Actual:<2> (a & b | c).", records.Single(r => r.Name == "Flaky_Timing").Message);
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Merge_NoAttempts_IsEmpty()
    {
        Assert.IsEmpty(AttemptMerger.Merge([]));
    }
}
