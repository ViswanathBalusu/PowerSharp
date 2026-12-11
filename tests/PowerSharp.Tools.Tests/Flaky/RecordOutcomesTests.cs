using System.Text.Json;
using PowerSharp.Flaky;
using PowerSharp.Reports;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Flaky;

/// <summary>Tests of the stored outcomes of a run and of the retry filter (T36.12.01, FR-TST-460, FR-TST-463).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RecordOutcomesTests
{
    private static TestRecord Record(string method, TestOutcome outcome, TestOutcome[]? attempts = null, string className = "Tests.Sample", string? name = null, string? message = null)
    {
        return new TestRecord("Suite", className, method, name ?? method, outcome, attempts ?? [outcome], TimeSpan.Zero, message, null);
    }

    private static readonly OutcomeMetadata s_metadata = new("12345", "abc123", OmitPassed: false);

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void ToJson_SmallRun_MatchesTheExpectedFile()
    {
        TestRecord[] tests =
        [
            Record("Fails", TestOutcome.Failed, [TestOutcome.Failed, TestOutcome.Failed], message: "no \"good\" <&>"),
            Record("Flaky", TestOutcome.Flaky, [TestOutcome.Failed, TestOutcome.Passed], message: "first try"),
            Record("Ok", TestOutcome.Passed),
            Record("Later", TestOutcome.Skipped),
        ];

        string json = RecordOutcomes.ToJson(tests, 2, s_metadata);

        const string expected = """
            {
              "schema": "powersharp-test-outcomes/1",
              "run": {
                "id": "12345",
                "commit": "abc123",
                "attempts": 2
              },
              "summary": {
                "total": 4,
                "passed": 1,
                "failed": 1,
                "flaky": 1,
                "skipped": 1
              },
              "tests": [
                {
                  "suite": "Suite",
                  "test": "Tests.Sample.Fails",
                  "outcome": "failed",
                  "attempts": [
                    "failed",
                    "failed"
                  ],
                  "message": "no \"good\" <&>"
                },
                {
                  "suite": "Suite",
                  "test": "Tests.Sample.Flaky",
                  "outcome": "flaky",
                  "attempts": [
                    "failed",
                    "passed"
                  ],
                  "message": "first try"
                },
                {
                  "suite": "Suite",
                  "test": "Tests.Sample.Ok",
                  "outcome": "passed",
                  "attempts": [
                    "passed"
                  ]
                },
                {
                  "suite": "Suite",
                  "test": "Tests.Sample.Later",
                  "outcome": "skipped",
                  "attempts": [
                    "skipped"
                  ]
                }
              ]
            }

            """;
        Assert.AreEqual(expected.ReplaceLineEndings("\n"), json);
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void ToJson_WithoutMetadataAndWithOmitPassed_LeavesThemOutButKeepsTheTotals()
    {
        TestRecord[] tests = [Record("Ok", TestOutcome.Passed), Record("Flaky", TestOutcome.Flaky, [TestOutcome.Failed, TestOutcome.Passed])];

        using var document = JsonDocument.Parse(RecordOutcomes.ToJson(tests, 1, new OutcomeMetadata(null, null, OmitPassed: true)));

        JsonElement root = document.RootElement;
        Assert.IsFalse(root.GetProperty("run").TryGetProperty("id", out _));
        Assert.IsFalse(root.GetProperty("run").TryGetProperty("commit", out _));
        Assert.AreEqual(2, root.GetProperty("summary").GetProperty("total").GetInt32());
        Assert.AreEqual(1, root.GetProperty("tests").GetArrayLength());
        Assert.AreEqual("flaky", root.GetProperty("tests")[0].GetProperty("outcome").GetString());
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void ToJson_Fixtures_IsByteIdenticalForAnyInputOrderAndHasNoTimestamps()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Trx");
        TrxResult[] first = [.. TrxReader.ReadAll([Path.Combine(root, "attempt1")])];
        TrxResult[] second = [.. TrxReader.ReadAll([Path.Combine(root, "attempt2")])];

        string a = RecordOutcomes.ToJson(AttemptMerger.Merge([first, second]), 2, s_metadata);
        string b = RecordOutcomes.ToJson(AttemptMerger.Merge([[.. first.Reverse()], [.. second.Reverse()]]), 2, s_metadata);

        Assert.AreEqual(a, b);
        Assert.IsFalse(a.Contains("2026", StringComparison.Ordinal), "no dates or times from the TRX files");
        Assert.IsFalse(a.Contains('\r', StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void ToJson_LongMessage_IsCutAtTwoThousandCharacters()
    {
        TestRecord[] tests = [Record("Fails", TestOutcome.Failed, message: new string('x', 5000))];

        using var document = JsonDocument.Parse(RecordOutcomes.ToJson(tests, 1, s_metadata));

        Assert.AreEqual(2000, document.RootElement.GetProperty("tests")[0].GetProperty("message").GetString()!.Length);
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void ToMarkdown_ListsFailedAndFlakyTestsSeparately()
    {
        TestRecord[] tests =
        [
            Record("Fails", TestOutcome.Failed, [TestOutcome.Failed, TestOutcome.Failed]),
            Record("Flaky_One", TestOutcome.Flaky, [TestOutcome.Failed, TestOutcome.Passed]),
            Record("Ok", TestOutcome.Passed),
        ];

        string markdown = RecordOutcomes.ToMarkdown(tests);

        StringAssert.Contains(markdown, "### Failed on every attempt (the run fails) (1)");
        StringAssert.Contains(markdown, "| Suite | Tests.Sample.Fails | failed, failed |");
        StringAssert.Contains(markdown, "### Flaky: failed, then passed on the retry (reported, the run passes) (1)");
        StringAssert.Contains(markdown, "| Suite | Tests.Sample.Flaky\\_One | failed, passed |");
        Assert.IsFalse(markdown.Contains("Tests.Sample.Ok", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void ToMarkdown_NothingFailed_SaysSo()
    {
        StringAssert.Contains(RecordOutcomes.ToMarkdown([Record("Ok", TestOutcome.Passed)]), "No test failed in this run.");
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void RetryFilter_OneTermPerMethodSortedEscapedAndDeduplicated()
    {
        TestRecord[] failed =
        [
            Record("Rows", TestOutcome.Failed, name: "Rows (1)", className: "N.Tests.B"),
            Record("Rows", TestOutcome.Failed, name: "Rows (2)", className: "N.Tests.B"),
            Record("A_Test", TestOutcome.Failed, className: "N.Tests.Outer+Inner"),
            Record("Odd(Name)=x|y", TestOutcome.Failed, className: "N.Tests.A"),
        ];

        string filter = RecordOutcomes.RetryFilter(failed);

        Assert.AreEqual(
            "FullyQualifiedName=N.Tests.A.Odd\\(Name\\)\\=x\\|y|FullyQualifiedName=N.Tests.B.Rows|FullyQualifiedName=N.Tests.Outer+Inner.A_Test",
            filter);
        Assert.AreEqual(3, RecordOutcomes.CountRetryMethods(failed));
    }

    [TestMethod]
    [Requirement("FR-TST-463")]
    public void CountFailed_CountsOnlyTestsThatFailedOnEveryAttempt()
    {
        TestRecord[] tests = [Record("A", TestOutcome.Failed), Record("B", TestOutcome.Flaky), Record("C", TestOutcome.Passed), Record("D", TestOutcome.Skipped)];

        Assert.AreEqual(1, RecordOutcomes.CountFailed(tests));
    }
}
