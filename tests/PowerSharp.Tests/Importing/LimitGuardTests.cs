// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Importing;

/// <summary>
/// Tests of the import limit guard and of the workbook limits record (T31.01.04, FR-IMP-003, FR-IMP-500): the defaults of spec 31 section 8.2, the
/// validation of the record, the "throws" behaviour with an exception that names the limit, the "truncate with PS3119" behaviour, the cumulative charge and
/// the cancellation checks that are part of the guard.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-500")]
public sealed class LimitGuardTests
{
    private static readonly ImportLimit s_throws = new(new LimitId("Test.MaxThings"), 10, LimitAction.Fail);
    private static readonly ImportLimit s_truncates = new(new LimitId("Test.MaxStrings"), 10, LimitAction.Clamp, DiagnosticDescriptors.PdfLimitReached.Code);
    private static readonly string[] s_truncationArguments = ["limit=Test.MaxStrings", "configured=10", "observed=11"];
    private static readonly string[] s_limitCodes = ["PS3104", "PS3131", "PS3135", "PS3137"];
    private static readonly ImportLimit s_silent = new(new LimitId("Test.MaxCandidates"), 10, LimitAction.Clamp);

    private static (LimitGuard Guard, CollectingDiagnosticsSink Sink, DiagnosticsReporter Reporter) NewGuard(CancellationToken cancellationToken = default)
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        return (new LimitGuard(reporter, 1, cancellationToken), sink, reporter);
    }

    // ---- Defaults and validation of WorkbookLimits ----

    [TestMethod]
    public void WorkbookLimits_Default_CarriesTheValuesOfSpecSection82()
    {
        WorkbookLimits limits = WorkbookLimits.Default;

        Assert.AreEqual(50_000_000L, limits.MaxCellsRead);
        Assert.AreEqual(10_000_000, limits.MaxSharedStrings);
        Assert.AreEqual(65_000, limits.MaxStyles);
        Assert.AreEqual(8_192, limits.MaxFormulaChars);
        Assert.AreEqual(new WorkbookLimits(), limits);
    }

    [TestMethod]
    public void WorkbookLimits_Rule_NamesTheLimitAndStatesWhatHappensOnExcess()
    {
        (WorkbookLimitKind Kind, string Name, long Value, LimitAction Action)[] expected =
        [
            (WorkbookLimitKind.MaxCellsRead, "WorkbookLimits.MaxCellsRead", 50_000_000, LimitAction.Fail),
            (WorkbookLimitKind.MaxSharedStrings, "WorkbookLimits.MaxSharedStrings", 10_000_000, LimitAction.Fail),
            (WorkbookLimitKind.MaxStyles, "WorkbookLimits.MaxStyles", 65_000, LimitAction.Fail),
            (WorkbookLimitKind.MaxFormulaChars, "WorkbookLimits.MaxFormulaChars", 8_192, LimitAction.Clamp),
        ];

        Assert.HasCount(Enum.GetValues<WorkbookLimitKind>().Length, expected);
        foreach ((WorkbookLimitKind kind, string name, long value, LimitAction action) in expected)
        {
            ImportLimit rule = WorkbookLimits.Default[kind];
            Assert.AreEqual(name, rule.Id.Name);
            Assert.AreEqual(value, rule.Value, name);
            Assert.AreEqual(action, rule.OnExcess, name);
            Assert.IsTrue(rule.Report.IsDefault, name);
        }
    }

    [TestMethod]
    public void WorkbookLimits_Rule_FollowsTheConfiguredValue()
    {
        var limits = new WorkbookLimits { MaxCellsRead = 100, MaxFormulaChars = 0 };

        Assert.AreEqual(100, limits[WorkbookLimitKind.MaxCellsRead].Value);
        Assert.AreEqual(0, limits[WorkbookLimitKind.MaxFormulaChars].Value);
        Assert.AreEqual(5, (limits with { MaxStyles = 5 })[WorkbookLimitKind.MaxStyles].Value);
        Assert.AreEqual(65_000, limits[WorkbookLimitKind.MaxStyles].Value);
    }

    [TestMethod]
    public void WorkbookLimits_ValueBelowTheSmallestMeaningfulOne_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new WorkbookLimits { MaxCellsRead = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new WorkbookLimits { MaxSharedStrings = -1 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new WorkbookLimits { MaxStyles = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new WorkbookLimits { MaxFormulaChars = -1 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = WorkbookLimits.Default with { MaxCellsRead = -5 });
    }

    [TestMethod]
    public void WorkbookLimits_UnknownKind_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = WorkbookLimits.Default[(WorkbookLimitKind)99]);
    }

    // ---- The "throws" behaviour ----

    [TestMethod]
    public void Check_ValueWithinTheLimit_DoesNothing()
    {
        (LimitGuard guard, CollectingDiagnosticsSink sink, _) = NewGuard();

        Assert.AreEqual(LimitDecision.WithinLimit, guard.Check(s_throws, 0));
        Assert.AreEqual(LimitDecision.WithinLimit, guard.Check(s_throws, 10));
        Assert.AreEqual(LimitDecision.WithinLimit, guard.Check(s_truncates, 10));
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Check_ValueAboveALimitThatThrows_ThrowsAnExceptionThatNamesTheLimit()
    {
        (LimitGuard guard, CollectingDiagnosticsSink sink, _) = NewGuard();
        var location = new DiagnosticLocation(PageIndex: 3);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => guard.Check(s_throws, 11, location));

        Assert.AreEqual("Test.MaxThings", exception.LimitId.Name);
        Assert.AreEqual(10, exception.ConfiguredValue);
        Assert.AreEqual(11, exception.ObservedValue);
        Assert.AreEqual(location, exception.Location);
        Assert.StartsWith("PS0511", exception.Code.Value);
        Assert.Contains("Test.MaxThings", exception.Message, StringComparison.Ordinal);
        Diagnostic reported = sink.Diagnostics.Single();
        Assert.AreEqual("PS0511", reported.Code.Value);
    }

    [TestMethod]
    public void Check_WorkbookLimitThatThrows_NamesTheRecordAndTheLimit()
    {
        (LimitGuard guard, _, _) = NewGuard();
        var limits = new WorkbookLimits { MaxCellsRead = 1000 };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => guard.Check(limits[WorkbookLimitKind.MaxCellsRead], 1001));

        Assert.AreEqual("WorkbookLimits.MaxCellsRead", exception.LimitId.Name);
        Assert.AreEqual(1000, exception.ConfiguredValue);
        Assert.AreEqual(1001, exception.ObservedValue);
    }

    // ---- The "truncate" behaviour ----

    [TestMethod]
    public void Check_ValueAboveALimitThatTruncates_ReportsPS3119AndAsksTheCallerToReduce()
    {
        (LimitGuard guard, CollectingDiagnosticsSink sink, _) = NewGuard();

        LimitDecision decision = guard.Check(s_truncates, 11);

        Assert.AreEqual(LimitDecision.Clamp, decision);
        Diagnostic reported = sink.Diagnostics.Single();
        Assert.AreEqual("PS3119", reported.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, reported.Severity);
        CollectionAssert.AreEqual(
            s_truncationArguments,
            reported.Arguments.Select(static a => a.Key + "=" + a.Value).ToArray());
    }

    [TestMethod]
    public void Check_RepeatedTruncationWithoutAggregator_IsDeduplicatedByTheReporter()
    {
        (LimitGuard guard, CollectingDiagnosticsSink sink, DiagnosticsReporter reporter) = NewGuard();

        for (int i = 0; i < 5; i++)
        {
            Assert.AreEqual(LimitDecision.Clamp, guard.Check(s_truncates, 50));
        }

        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual(5, reporter.Complete().Entries.Single().Count);
    }

    [TestMethod]
    public void Check_TruncationWithAnAggregator_IsReportedOncePerUnitWithItsCount()
    {
        (LimitGuard guard, CollectingDiagnosticsSink sink, DiagnosticsReporter reporter) = NewGuard();
        var aggregator = new ImportDiagnosticAggregator(reporter, "page:2");
        guard.Aggregator = aggregator;

        Assert.AreEqual(LimitDecision.Clamp, guard.Check(s_truncates, 11));
        Assert.AreEqual(LimitDecision.Clamp, guard.Check(s_truncates, 12));
        Assert.AreEqual(LimitDecision.Clamp, guard.Check(s_truncates, 13));
        Assert.IsEmpty(sink.Diagnostics, "Nothing is delivered before the unit completes.");
        IReadOnlyDictionary<string, int> counts = aggregator.Complete();

        Assert.AreEqual(3, counts["PS3119"]);
        Diagnostic only = sink.Diagnostics.Single();
        Assert.AreEqual("PS3119", only.Code.Value);
        Assert.AreEqual(3, only.Occurrences);
    }

    [TestMethod]
    public void Check_TruncationReportsTheCodeThatTheLimitNames()
    {
        (LimitGuard guard, CollectingDiagnosticsSink sink, _) = NewGuard();
        (string Name, DiagnosticDescriptor Descriptor)[] rules =
        [
            ("Test.A", DiagnosticDescriptors.PdfSyntaxRecovered),
            ("Test.B", DiagnosticDescriptors.HtmlCssIgnored),
            ("Test.C", DiagnosticDescriptors.ImportResourceUnavailable),
            ("Test.D", DiagnosticDescriptors.HtmlStructureLimited),
        ];

        foreach ((string name, DiagnosticDescriptor descriptor) in rules)
        {
            Assert.AreEqual(LimitDecision.Clamp, guard.Check(new ImportLimit(new LimitId(name), 0, LimitAction.Clamp, descriptor.Code), 1));
        }

        CollectionAssert.AreEqual(s_limitCodes, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
    }

    [TestMethod]
    public void Check_TruncationOfALimitWithoutAReportCode_ReportsNothing()
    {
        (LimitGuard guard, CollectingDiagnosticsSink sink, _) = NewGuard();

        Assert.AreEqual(LimitDecision.Clamp, guard.Check(s_silent, 11));
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Check_TruncationWithACodeThatIsNotALimitCode_IsRejected()
    {
        (LimitGuard guard, _, _) = NewGuard();
        var limit = new ImportLimit(new LimitId("Test.MaxOther"), 1, LimitAction.Clamp, DiagnosticDescriptors.PdfXrefRepaired.Code);

        Assert.ThrowsExactly<ArgumentException>(() => guard.Check(limit, 2));
    }

    // ---- Charges ----

    [TestMethod]
    public void Charge_Accumulates_AndFailsBeforeTheTotalPassesTheLimit()
    {
        (LimitGuard guard, _, _) = NewGuard();

        Assert.AreEqual(6, guard.Charge(s_throws, 6));
        Assert.AreEqual(4, guard.Charge(s_throws, 4));
        Assert.AreEqual(10, guard.GetCharged(s_throws));
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => guard.Charge(s_throws, 1));

        Assert.AreEqual("Test.MaxThings", exception.LimitId.Name);
        Assert.AreEqual(10, exception.ConfiguredValue);
        Assert.AreEqual(11, exception.ObservedValue);
        Assert.AreEqual(10, guard.GetCharged(s_throws), "A failed charge leaves the total unchanged.");
    }

    [TestMethod]
    public void Charge_OnALimitThatTruncates_GrantsOnlyWhatFits()
    {
        (LimitGuard guard, CollectingDiagnosticsSink sink, _) = NewGuard();

        Assert.AreEqual(7, guard.Charge(s_truncates, 7));
        Assert.AreEqual(3, guard.Charge(s_truncates, 8));
        Assert.AreEqual(10, guard.GetCharged(s_truncates));
        Assert.AreEqual(0, guard.Charge(s_truncates, 2));
        Assert.AreEqual(0, guard.Charge(s_truncates, 0));
        Assert.AreEqual("PS3119", sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void Charge_HugeAmount_DoesNotOverflow()
    {
        (LimitGuard guard, _, _) = NewGuard();
        Assert.AreEqual(5, guard.Charge(s_throws, 5));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => guard.Charge(s_throws, long.MaxValue));

        Assert.AreEqual(long.MaxValue, exception.ObservedValue);
    }

    [TestMethod]
    public void ResetCharged_StartsTheTotalOver_AndTotalsOfDifferentLimitsAreSeparate()
    {
        (LimitGuard guard, _, _) = NewGuard();
        Assert.AreEqual(10, guard.Charge(s_throws, 10));
        Assert.AreEqual(10, guard.Charge(s_truncates, 10));

        guard.ResetCharged(s_throws);

        Assert.AreEqual(0, guard.GetCharged(s_throws));
        Assert.AreEqual(10, guard.GetCharged(s_truncates));
        Assert.AreEqual(10, guard.Charge(s_throws, 10));
    }

    [TestMethod]
    public void Charge_ZeroOnTheLimit_IsWithinTheLimit()
    {
        (LimitGuard guard, _, _) = NewGuard();
        var zero = new ImportLimit(new LimitId("Test.MaxNone"), 0, LimitAction.Fail);

        Assert.AreEqual(0, guard.Charge(zero, 0));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => guard.Charge(zero, 1));
    }

    // ---- Cancellation ----

    [TestMethod]
    public void Check_CancelledToken_ThrowsOperationCanceledBeforeLookingAtTheValue()
    {
        using var source = new CancellationTokenSource();
        (LimitGuard guard, CollectingDiagnosticsSink sink, _) = NewGuard(source.Token);
        Assert.AreEqual(LimitDecision.WithinLimit, guard.Check(s_throws, 1));

        source.Cancel();

        OperationCanceledException exception = Assert.ThrowsExactly<OperationCanceledException>(() => guard.Check(s_throws, 1));
        Assert.AreEqual(source.Token, exception.CancellationToken);
        Assert.ThrowsExactly<OperationCanceledException>(() => guard.Check(s_throws, 100));
        Assert.IsEmpty(sink.Diagnostics, "A cancelled import reports no limit.");
    }

    [TestMethod]
    public void Charge_CancelledToken_ThrowsAndChargesNothing()
    {
        using var source = new CancellationTokenSource();
        (LimitGuard guard, _, _) = NewGuard(source.Token);
        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => guard.Charge(s_throws, 1));
        Assert.AreEqual(0, guard.GetCharged(s_throws));
    }

    [TestMethod]
    public void Tick_LooksAtTheTokenOnEveryIntervalCall()
    {
        using var source = new CancellationTokenSource();
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var guard = new LimitGuard(reporter, 3, source.Token);
        guard.Tick();
        source.Cancel();

        guard.Tick();
        Assert.ThrowsExactly<OperationCanceledException>(() => guard.Tick());
        Assert.ThrowsExactly<OperationCanceledException>(() => guard.ThrowIfCancellationRequested());
    }

    [TestMethod]
    public void ThrowIfCancellationRequested_UncancelledToken_DoesNothing()
    {
        (LimitGuard guard, _, _) = NewGuard();

        guard.ThrowIfCancellationRequested();
        guard.Tick();

        Assert.IsFalse(guard.CancellationToken.IsCancellationRequested);
    }

    [TestMethod]
    public void ScopeConstructor_UsesTheCancellationAndTheReporterOfTheScope()
    {
        using var source = new CancellationTokenSource();
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: source.Token);
        var guard = new LimitGuard(scope, 1);

        Assert.AreEqual(LimitDecision.Clamp, guard.Check(s_truncates, 11));
        Assert.AreEqual("PS3119", sink.Diagnostics.Single().Code.Value);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => guard.Check(s_throws, 11));

        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => guard.Check(s_throws, 1));
        Assert.AreEqual(scope.Cancellation, guard.CancellationToken);
    }

    [TestMethod]
    public void ScopeConstructor_DefaultInterval_StillChecksCancellationAtEveryLimitCheck()
    {
        using var source = new CancellationTokenSource();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), cancellation: source.Token);
        var guard = new LimitGuard(scope);
        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => guard.Check(s_throws, 1));
    }

    // ---- Arguments ----

    [TestMethod]
    public void Constructors_InvalidArguments_AreRejected()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        Assert.ThrowsExactly<ArgumentNullException>(() => new LimitGuard((OperationScope)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new LimitGuard((DiagnosticsReporter)null!, CancellationToken.None));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LimitGuard(reporter, 0, CancellationToken.None));
    }

    [TestMethod]
    public void Check_InvalidArguments_AreRejected()
    {
        (LimitGuard guard, _, _) = NewGuard();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => guard.Check(s_throws, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => guard.Charge(s_throws, -1));
        Assert.ThrowsExactly<ArgumentException>(() => guard.Check(default, 1));
        Assert.ThrowsExactly<ArgumentException>(() => guard.Charge(default, 1));
        Assert.ThrowsExactly<ArgumentException>(() => guard.Check(new ImportLimit(new LimitId("Test.Negative"), -1, LimitAction.Fail), 1));
        Assert.ThrowsExactly<ArgumentException>(() => guard.GetCharged(default));
        Assert.ThrowsExactly<ArgumentException>(() => guard.ResetCharged(default));
    }
}
