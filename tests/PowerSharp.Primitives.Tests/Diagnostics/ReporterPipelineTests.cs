// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>
/// Tests of the reporter pipeline of spec 05 section 6.1 (T05.01.03, FR-DIA-040 to FR-DIA-049, FR-DIA-112, TR-DIA-001).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ReporterPipelineTests
{
    private static readonly DiagnosticCode s_clampedCode = DiagnosticCode.Parse("PS0411");
    private static readonly DiagnosticCode s_otherCode = DiagnosticCode.Parse("PS0412");
    private static readonly DiagnosticCode s_suppressedSummaryCode = DiagnosticCode.Parse("PS0501");
    private static readonly DiagnosticCode s_limitReachedCode = DiagnosticCode.Parse("PS0502");
    private static readonly DiagnosticCode s_abortedCode = DiagnosticCode.Parse("PS0504");

    private static readonly DiagnosticDescriptor s_clamped = new(
        s_clampedCode,
        "ValueClamped",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.MinorFormattingLoss,
        CompositeFormatTemplate.Parse("The value {value} of {attribute} was clamped."),
        "ps0411");

    private static readonly DiagnosticDescriptor s_other = new(
        s_otherCode,
        "OtherProblem",
        DiagnosticSeverity.Info,
        DiagnosticCategory.UnexpectedContent,
        CompositeFormatTemplate.Parse("Something else happened."),
        "ps0412");

    private static readonly DiagnosticDescriptor s_third = new(
        DiagnosticCode.Parse("PS0413"),
        "ThirdProblem",
        DiagnosticSeverity.Info,
        DiagnosticCategory.UnexpectedContent,
        CompositeFormatTemplate.Parse("A third thing happened."),
        "ps0413");

    /// <summary>How a case of the pipeline table overrides the severity of PS0411, which is raised as a warning.</summary>
    public enum OverrideKind
    {
        /// <summary>No override.</summary>
        None,

        /// <summary>Warning becomes error.</summary>
        Up,

        /// <summary>Warning becomes info.</summary>
        Down,
    }

    /// <summary>Which cap a case of the pipeline table configures.</summary>
    public enum CapKind
    {
        /// <summary>Caps far above the three raised diagnostics.</summary>
        None,

        /// <summary><c>maxPerCode</c> 1.</summary>
        PerCode,

        /// <summary><c>maxTotal</c> 1.</summary>
        Total,
    }

    /// <summary>Gets or sets the test context, for the allocation measurements.</summary>
    public TestContext TestContext { get; set; } = null!;

    // ---------------------------------------------------------------- TR-DIA-001: every combination

    public static IEnumerable<(bool Suppressed, OverrideKind Override, DiagnosticSeverity Minimum, bool Duplicates, CapKind Cap)> PipelineCases()
    {
        foreach (bool suppressed in new[] { false, true })
        {
            foreach (OverrideKind kind in Enum.GetValues<OverrideKind>())
            {
                foreach (DiagnosticSeverity minimum in Enum.GetValues<DiagnosticSeverity>())
                {
                    foreach (bool duplicates in new[] { false, true })
                    {
                        foreach (CapKind cap in Enum.GetValues<CapKind>())
                        {
                            yield return (suppressed, kind, minimum, duplicates, cap);
                        }
                    }
                }
            }
        }
    }

    public static string PipelineCaseName(System.Reflection.MethodInfo method, object[] data)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{method.Name} (suppressed={data[0]}, override={data[1]}, minimum={data[2]}, duplicates={data[3]}, cap={data[4]})");
    }

    [TestMethod]
    [Requirement("TR-DIA-001")]
    [Requirement("FR-DIA-041")]
    [Requirement("FR-DIA-042")]
    [Requirement("FR-DIA-043")]
    [Requirement("FR-DIA-044")]
    [Requirement("FR-DIA-062")]
    [DynamicData(nameof(PipelineCases), DynamicDataDisplayName = nameof(PipelineCaseName))]
    public void Pipeline_EveryCombination_DeliversCountsAndSummarizesAsSpecified(
        bool suppressed, OverrideKind overrideKind, DiagnosticSeverity minimum, bool duplicates, CapKind cap)
    {
        DiagnosticSeverity? overridden = overrideKind switch
        {
            OverrideKind.Up => DiagnosticSeverity.Error,
            OverrideKind.Down => DiagnosticSeverity.Info,
            _ => null,
        };
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(
            sink,
            minimum,
            maxPerCode: cap == CapKind.PerCode ? 1 : 100,
            maxTotal: cap == CapKind.Total ? 1 : 100,
            suppressed: suppressed ? [s_clampedCode] : null,
            severityOverrides: overridden is { } value ? [new KeyValuePair<DiagnosticCode, DiagnosticSeverity>(s_clampedCode, value)] : null);

        for (int i = 0; i < 3; i++)
        {
            string attribute = duplicates ? "val" : "val" + i.ToString(CultureInfo.InvariantCulture);
            reporter.Report(s_clamped, new DiagnosticLocation("/ppt/slides/slide1.xml"), [new("value", "7"), new("attribute", attribute)]);
        }

        DiagnosticSummary summary = reporter.Complete();

        // The expectation, step by step from spec 05 section 6.1.
        DiagnosticSeverity effective = overridden ?? DiagnosticSeverity.Warning;
        bool passes = !suppressed && effective >= minimum;
        int candidates = passes ? (duplicates ? 1 : 3) : 0;
        int expectedDelivered = cap == CapKind.None ? candidates : Math.Min(candidates, 1);
        int perCodeCapped = cap == CapKind.PerCode ? candidates - expectedDelivered : 0;
        int totalCapped = cap == CapKind.Total ? candidates - expectedDelivered : 0;
        int expectedDropped = (passes ? 0 : 3) + perCodeCapped + totalCapped;
        bool expectSummaryDiagnostic = perCodeCapped > 0 && DiagnosticSeverity.Info >= minimum;
        bool expectLimitReached = totalCapped > 0 && DiagnosticSeverity.Warning >= minimum;

        Diagnostic[] delivered = [.. sink.Diagnostics.Where(static d => d.Code == s_clampedCode)];
        Assert.HasCount(expectedDelivered, delivered);
        foreach (Diagnostic diagnostic in delivered)
        {
            Assert.AreEqual(effective, diagnostic.Severity);
        }

        Diagnostic[] summaries = [.. sink.Diagnostics.Where(static d => d.Code == s_suppressedSummaryCode)];
        Assert.HasCount(expectSummaryDiagnostic ? 1 : 0, summaries);
        if (expectSummaryDiagnostic)
        {
            Assert.AreEqual(perCodeCapped, summaries[0].Occurrences);
            Assert.AreEqual(perCodeCapped.ToString(CultureInfo.InvariantCulture), Argument(summaries[0], "count"));
        }

        Assert.HasCount(expectLimitReached ? 1 : 0, sink.Diagnostics.Where(static d => d.Code == s_limitReachedCode));

        DiagnosticSummaryEntry entry = summary.Entries.Single(static e => e.Code == s_clampedCode);
        Assert.AreEqual(3, entry.Count, "Every occurrence is counted, delivered or not.");
        Assert.AreEqual(suppressed ? DiagnosticSeverity.Warning : effective, entry.Severity, "Suppression stops before the override.");
        Assert.AreEqual(expectedDropped, summary.Dropped);
    }

    // ---------------------------------------------------------------- Steps 1 to 3

    [TestMethod]
    [Requirement("FR-DIA-062")]
    public void Suppression_TakesPrecedenceOverOverride()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(
            sink,
            suppressed: [s_clampedCode],
            severityOverrides: [new(s_clampedCode, DiagnosticSeverity.Error)]);

        Assert.IsFalse(reporter.IsEnabled(s_clamped));
        reporter.Report(s_clamped);

        Assert.AreEqual(0, sink.Count);
        DiagnosticSummary summary = reporter.Complete();
        Assert.AreEqual(1, summary.Dropped);
        Assert.AreEqual(DiagnosticSeverity.Warning, summary.Entries.Single().Severity, "A suppressed code keeps its raised severity.");
    }

    [TestMethod]
    [Requirement("FR-DIA-062")]
    [DataRow(DiagnosticSeverity.Warning, DiagnosticSeverity.Error)]
    [DataRow(DiagnosticSeverity.Warning, DiagnosticSeverity.Info)]
    [DataRow(DiagnosticSeverity.Info, DiagnosticSeverity.Warning)]
    public void Override_ChangesTheDeliveredSeverityInBothDirections(DiagnosticSeverity raised, DiagnosticSeverity overridden)
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, severityOverrides: [new(s_clampedCode, overridden)]);
        Diagnostic diagnostic = Make(severity: raised);

        reporter.Report(diagnostic);

        Diagnostic delivered = sink.Diagnostics.Single();
        Assert.AreEqual(overridden, delivered.Severity);
        Assert.AreEqual(diagnostic with { Severity = overridden }, delivered);
    }

    [TestMethod]
    [Requirement("FR-DIA-062")]
    public void Override_UpAboveTheMinimumEnablesALowerRaisedSeverity()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(
            sink,
            DiagnosticSeverity.Warning,
            severityOverrides: [new(s_otherCode, DiagnosticSeverity.Error)]);

        Assert.IsTrue(reporter.IsEnabled(s_other), "PS0412 is raised as info but delivered as error.");
        Assert.IsFalse(reporter.IsEnabled(DiagnosticCode.Parse("PS0413"), DiagnosticSeverity.Info));
        reporter.Report(s_other);
        Assert.AreEqual(DiagnosticSeverity.Error, sink.Diagnostics.Single().Severity);
    }

    [TestMethod]
    [Requirement("FR-DIA-041")]
    public void MinimumSeverity_DropsAndCountsLowerSeverities()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, DiagnosticSeverity.Warning);

        reporter.Report(s_other);
        reporter.Report(s_clamped, arguments: [new("value", "1"), new("attribute", "a")]);

        Assert.AreEqual(s_clampedCode, sink.Diagnostics.Single().Code);
        DiagnosticSummary summary = reporter.Complete();
        Assert.AreEqual(1, summary.Dropped);
        Assert.HasCount(2, summary.Entries);
    }

    // ---------------------------------------------------------------- Step 4: de-duplication

    [TestMethod]
    [Requirement("FR-DIA-042")]
    public void Deduplication_UsesTheRaiseSiteKeyInsteadOfTheMessage()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var location = new DiagnosticLocation("/ppt/slides/slide1.xml");

        reporter.Report(s_clamped, location, [new("value", "1"), new("attribute", "x")], deduplicationKey: "x");
        reporter.Report(s_clamped, location, [new("value", "2"), new("attribute", "x")], deduplicationKey: "x");
        reporter.Report(s_clamped, location, [new("value", "2"), new("attribute", "y")], deduplicationKey: "y");

        Assert.HasCount(2, sink.Diagnostics);
        StringAssert.Contains(sink.Diagnostics[0].Message, "value 1");
        DiagnosticSummary summary = reporter.Complete();
        Assert.AreEqual(3, summary.Entries.Single().Count, "The repeat counts as an occurrence.");
        Assert.AreEqual(0, summary.Dropped, "A repeat is merged, not dropped.");
    }

    [TestMethod]
    [Requirement("FR-DIA-042")]
    public void Deduplication_DefaultsToTheMessageText()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        reporter.Report(Make(message: "Same."));
        reporter.Report(Make(message: "Same."));
        reporter.Report(Make(message: "Different."));
        reporter.Report(Make(message: "Same."), "explicit key");

        string[] expected = ["Same.", "Different.", "Same."];
        CollectionAssert.AreEqual(expected, sink.Diagnostics.Select(static d => d.Message).ToArray());
    }

    [TestMethod]
    [Requirement("FR-DIA-042")]
    public void Deduplication_IsPerCodeAndPartName()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        reporter.Report(Make(message: "M.", location: new DiagnosticLocation("/a.xml")), "k");
        reporter.Report(Make(message: "M.", location: new DiagnosticLocation("/b.xml")), "k");
        reporter.Report(Make(message: "M.", location: new DiagnosticLocation("/a.xml", Line: 9)), "k");
        reporter.Report(Make(code: "PS0412", message: "M.", location: new DiagnosticLocation("/a.xml")), "k");
        reporter.Report(Make(message: "M."), "k");

        Assert.HasCount(4, sink.Diagnostics, "Same code, part and key is a repeat whatever the line; another part, code or no part is not.");
    }

    [TestMethod]
    [Requirement("FR-DIA-042")]
    public void DeduplicationKey_CombinesCodePartAndKey()
    {
        Diagnostic diagnostic = Make(message: "Text.", location: new DiagnosticLocation("/p.xml"));

        Assert.AreEqual(new DeduplicationKey(s_clampedCode, "/p.xml", "Text."), DeduplicationKey.For(diagnostic, null));
        Assert.AreEqual(new DeduplicationKey(s_clampedCode, "/p.xml", "attr"), DeduplicationKey.For(diagnostic, "attr"));
        Assert.AreNotEqual(new DeduplicationKey(s_clampedCode, "/P.xml", "attr"), DeduplicationKey.For(diagnostic, "attr"), "Part names compare ordinally.");
        Assert.AreEqual(new DeduplicationKey(s_clampedCode, null, "Text."), DeduplicationKey.For(Make(message: "Text."), null));
    }

    // ---------------------------------------------------------------- Steps 5 and 6: caps

    [TestMethod]
    [Requirement("FR-DIA-043")]
    public void PerCodeCap_SummarizesEachCodeOnceAtTheEndInCodeOrder()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, maxPerCode: 2);

        for (int i = 0; i < 5; i++)
        {
            reporter.Report(Make(code: "PS0412", message: Numbered(i)));
            reporter.Report(Make(code: "PS0411", message: Numbered(i)));
        }

        Assert.HasCount(4, sink.Diagnostics, "Nothing about the cap is delivered before the operation ends.");
        DiagnosticSummary summary = reporter.Complete();

        Diagnostic[] summaries = [.. sink.Diagnostics.Skip(4)];
        Assert.HasCount(2, summaries);
        Assert.AreEqual("PS0411", Argument(summaries[0], "code"));
        Assert.AreEqual("PS0412", Argument(summaries[1], "code"));
        foreach (Diagnostic diagnostic in summaries)
        {
            Assert.AreEqual(s_suppressedSummaryCode, diagnostic.Code);
            Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
            Assert.AreEqual(DiagnosticCategory.Limits, diagnostic.Category);
            Assert.AreEqual(3, diagnostic.Occurrences);
            Assert.AreEqual("3", Argument(diagnostic, "count"));
            Assert.AreEqual("2", Argument(diagnostic, "maxPerCode"));
        }

        Assert.AreEqual("3 further diagnostics with code PS0411 were dropped after the per-code limit of 2.", summaries[0].Message);
        Assert.AreEqual(6, summary.Dropped);
        Assert.AreEqual(5, summary.Entries.Single(static e => e.Code == s_clampedCode).Count);
        Assert.AreEqual(6, summary.Entries.Single(static e => e.Code == s_suppressedSummaryCode).Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-044")]
    public void TotalCap_DeliversPs0502OnceAndDropsTheRest()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, maxTotal: 3);

        for (int i = 0; i < 10; i++)
        {
            reporter.Report(Make(message: Numbered(i)));
        }

        Diagnostic[] delivered = [.. sink.Diagnostics];
        Assert.HasCount(4, delivered);
        Assert.AreEqual(s_limitReachedCode, delivered[3].Code);
        Assert.AreEqual(DiagnosticSeverity.Warning, delivered[3].Severity);
        Assert.AreEqual("3", Argument(delivered[3], "maxTotal"));

        DiagnosticSummary summary = reporter.Complete();
        Assert.HasCount(4, sink.Diagnostics, "No summary at the end for the total cap.");
        Assert.AreEqual(7, summary.Dropped);
        Assert.AreEqual(10, summary.Entries.Single(static e => e.Code == s_clampedCode).Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-044")]
    public void TotalCap_ExactlyReachedDeliversNoPs0502()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, maxTotal: 2);

        reporter.Report(Make(message: "A."));
        reporter.Report(Make(message: "B."));
        reporter.Report(Make(message: "A."));
        reporter.Complete();

        Assert.HasCount(2, sink.Diagnostics, "A repeat after the cap is a repeat, not an overflow.");
    }

    [TestMethod]
    [Requirement("FR-DIA-043")]
    [Requirement("FR-DIA-044")]
    public void Caps_OwnDiagnosticsObeySuppressionAndMinimumSeverity()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, maxPerCode: 1, maxTotal: 2, suppressed: [s_limitReachedCode, s_suppressedSummaryCode]);

        for (int i = 0; i < 3; i++)
        {
            reporter.Report(Make(message: Numbered(i)));
            reporter.Report(Make(code: "PS0412", message: Numbered(i)));
            reporter.Report(Make(code: "PS0413", message: Numbered(i)));
        }

        reporter.Complete();
        Assert.IsTrue(sink.Diagnostics.All(static d => d.Code != s_limitReachedCode && d.Code != s_suppressedSummaryCode));
    }

    // ---------------------------------------------------------------- Step 8: sink isolation and abort

    [TestMethod]
    [Requirement("FR-DIA-046")]
    public void ThrowingSink_IsDisabledAndTheOperationContinues()
    {
        int calls = 0;
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Callback(_ =>
        {
            calls++;
            throw new InvalidOperationException("Sink failure.");
        }));

        reporter.Report(Make(message: "A."));
        reporter.Report(Make(message: "B."));

        Assert.AreEqual(1, calls, "The sink is not called again after it threw.");
        Assert.IsFalse(reporter.IsEnabled(s_clamped), "Raise sites stop building messages for a disabled sink.");
        Diagnostic failure = reporter.SinkFailure!;
        Assert.IsNotNull(failure);
        Assert.AreEqual(DiagnosticCode.Parse("PS0503"), failure.Code);
        Assert.AreEqual("System.InvalidOperationException", Argument(failure, "exceptionType"));
        StringAssert.Contains(Argument(failure, "sinkType"), "CallbackSink");
        StringAssert.Contains(failure.Message, "was disabled for the rest of the operation");

        DiagnosticSummary summary = reporter.Complete();
        Assert.IsFalse(summary.Entries.Any(static e => e.Code.Value == "PS0503"), "PS0503 goes to telemetry only.");
        Assert.AreEqual(2, summary.Entries.Single().Count);
        Assert.IsFalse(reporter.IsAborted);
    }

    [TestMethod]
    [Requirement("FR-DIA-046")]
    public void ThrowingSink_StillHonoursAbortAt()
    {
        var reporter = new DiagnosticsReporter(
            DiagnosticsSinks.Callback(static _ => throw new InvalidOperationException()),
            abortAt: DiagnosticSeverity.Error);

        reporter.Report(Make(message: "A."));
        Assert.IsTrue(reporter.IsEnabled(s_clampedCode, DiagnosticSeverity.Error));
        Assert.IsFalse(reporter.IsEnabled(s_clampedCode, DiagnosticSeverity.Warning));
        reporter.Report(Make(severity: DiagnosticSeverity.Error, message: "B."));

        Assert.IsTrue(reporter.IsAborted);
    }

    [TestMethod]
    [Requirement("FR-DIA-045")]
    public void SinkAbort_SetsTheFlagAndCheckpointThrowsAfterDeliveringPs0504()
    {
        var collected = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Callback(d =>
        {
            collected.Report(d);
            return d.Message == "Stop." ? DiagnosticAction.Abort : DiagnosticAction.Continue;
        }));

        reporter.Report(Make(message: "Go."));
        reporter.ThrowIfAborted();
        Assert.IsFalse(reporter.IsAborted);
        Assert.IsNull(reporter.AbortDiagnostic);

        reporter.Report(Make(message: "Stop.", location: new DiagnosticLocation("/x.xml")));
        reporter.Report(Make(message: "Later."));
        Assert.IsTrue(reporter.IsAborted);
        Assert.AreEqual("Stop.", reporter.AbortDiagnostic!.Message);
        Assert.AreEqual(3, collected.Count, "The operation runs on until its next checkpoint.");

        DiagnosticAbortedException exception = Assert.ThrowsExactly<DiagnosticAbortedException>(reporter.ThrowIfAborted);
        Assert.AreSame(reporter.AbortDiagnostic, exception.Diagnostic);
        Assert.AreEqual("The operation was aborted because diagnostic PS0411 was reported.", exception.Message);
        Diagnostic aborted = collected.Diagnostics[^1];
        Assert.AreEqual(s_abortedCode, aborted.Code);
        Assert.AreEqual(DiagnosticSeverity.Error, aborted.Severity);
        Assert.AreEqual("/x.xml", aborted.Location?.PartName);

        Assert.ThrowsExactly<DiagnosticAbortedException>(reporter.ThrowIfAborted);
        Assert.AreEqual(4, collected.Count, "PS0504 is delivered once per operation.");
    }

    [TestMethod]
    [Requirement("FR-DIA-045")]
    [DataRow(DiagnosticSeverity.Info, false)]
    [DataRow(DiagnosticSeverity.Warning, true)]
    [DataRow(DiagnosticSeverity.Error, true)]
    public void AbortAt_AbortsAtOrAboveTheSeverity(DiagnosticSeverity raised, bool aborts)
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink(), abortAt: DiagnosticSeverity.Warning);

        reporter.Report(Make(severity: raised));

        Assert.AreEqual(aborts, reporter.IsAborted);
    }

    [TestMethod]
    [Requirement("FR-DIA-045")]
    [Requirement("FR-DIA-049")]
    public void AbortAt_WorksWithTheNullSink()
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null, abortAt: DiagnosticSeverity.Warning);

        Assert.IsFalse(reporter.IsEnabled(s_other), "Info is below abortAt and the Null sink wants nothing.");
        Assert.IsTrue(reporter.IsEnabled(s_clamped), "A warning would abort, so the raise site must report it.");
        reporter.Report(s_clamped);

        Assert.IsTrue(reporter.IsAborted);
        Assert.ThrowsExactly<DiagnosticAbortedException>(reporter.ThrowIfAborted);
    }

    [TestMethod]
    [Requirement("FR-DIA-045")]
    public void AbortAt_DoesNotApplyToDiagnosticsThatAreNotDelivered()
    {
        var reporter = new DiagnosticsReporter(
            new CollectingDiagnosticsSink(),
            DiagnosticSeverity.Error,
            suppressed: [s_otherCode],
            abortAt: DiagnosticSeverity.Info);

        reporter.Report(Make(severity: DiagnosticSeverity.Warning));
        reporter.Report(Make(code: "PS0412", severity: DiagnosticSeverity.Error));

        Assert.IsFalse(reporter.IsAborted);
    }

    // ---------------------------------------------------------------- IsEnabled (FR-DIA-049)

    [TestMethod]
    [Requirement("FR-DIA-049")]
    public void IsEnabled_FollowsSinkMinimumAndSuppression()
    {
        Assert.IsFalse(new DiagnosticsReporter(DiagnosticsSinks.Null).IsEnabled(s_clampedCode, DiagnosticSeverity.Error));

        var reporter = new DiagnosticsReporter(
            DiagnosticsSinks.Filter(new CollectingDiagnosticsSink(), DiagnosticSeverity.Error),
            DiagnosticSeverity.Warning,
            suppressed: [s_otherCode]);
        Assert.IsFalse(reporter.IsEnabled(s_clampedCode, DiagnosticSeverity.Info), "Below the minimum.");
        Assert.IsFalse(reporter.IsEnabled(s_clampedCode, DiagnosticSeverity.Warning), "The sink declines warnings.");
        Assert.IsTrue(reporter.IsEnabled(s_clampedCode, DiagnosticSeverity.Error));
        Assert.IsFalse(reporter.IsEnabled(s_otherCode, DiagnosticSeverity.Error), "Suppressed.");
        Assert.IsFalse(reporter.IsEnabled(s_clampedCode, (DiagnosticSeverity)40), "Not a severity.");
    }

    [TestMethod]
    [Requirement("FR-DIA-049")]
    public void IsEnabled_IgnoresCaps()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink(), maxPerCode: 1, maxTotal: 1);
        reporter.Report(Make(message: "A."));
        reporter.Report(Make(message: "B."));

        Assert.IsTrue(reporter.IsEnabled(s_clamped), "Capped diagnostics are still counted, so raise sites keep reporting them.");
    }

    [TestMethod]
    [Requirement("FR-DIA-049")]
    [Requirement("FR-DIA-025")]
    public void DisabledPath_AllocatesNothing()
    {
        var nullReporter = new DiagnosticsReporter(DiagnosticsSinks.Null);
        var ruledReporter = new DiagnosticsReporter(
            new CollectingDiagnosticsSink(),
            DiagnosticSeverity.Warning,
            suppressed: [s_clampedCode],
            severityOverrides: [new(DiagnosticCode.Parse("PS0499"), DiagnosticSeverity.Error)]);
        int built = 0;

        // The first run warms up tiered compilation, whose one-time transitions can allocate a few bytes on this thread.
        MeasureDisabledPath(nullReporter, ruledReporter, ref built);
        long allocated = MeasureDisabledPath(nullReporter, ruledReporter, ref built);

        // Informative timings only: NFR-DIA-001 is verified by a benchmark, and shared test machines are noisy.
        TimeChecks(nullReporter, s_clamped);
        TimeChecks(ruledReporter, s_clamped);
        double nullNanoseconds = TimeChecks(nullReporter, s_clamped);
        double ruledNanoseconds = TimeChecks(ruledReporter, s_clamped);
        TestContext.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Disabled path: {allocated} bytes for 300000 raise-site checks; about {nullNanoseconds:F2} ns per check without code rules, {ruledNanoseconds:F2} ns with suppression and overrides."));
        Assert.AreEqual(0L, allocated);
        Assert.AreEqual(0, built);
    }

    private static double TimeChecks(DiagnosticsReporter reporter, DiagnosticDescriptor descriptor)
    {
        const int Iterations = 1_000_000;
        int enabled = 0;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int i = 0; i < Iterations; i++)
        {
            if (reporter.IsEnabled(descriptor))
            {
                enabled++;
            }
        }

        double nanoseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalNanoseconds / Iterations;
        Assert.AreEqual(0, enabled);
        return nanoseconds;
    }

    private static long MeasureDisabledPath(DiagnosticsReporter nullReporter, DiagnosticsReporter ruledReporter, ref int built)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100_000; i++)
        {
            RaiseSite(nullReporter, ref built);
            RaiseSite(ruledReporter, ref built);
            RaiseOther(ruledReporter, ref built);
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [TestMethod]
    [Requirement("FR-DIA-049")]
    public void CountedPaths_WithARaiseSiteKey_AllocateNothing()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, maxPerCode: 1, maxTotal: 2);
        var location = new DiagnosticLocation("/p.xml");

        // Prime: PS0411 delivered once and capped, PS0412 delivered, then PS0502 and a total-capped PS0413.
        reporter.Report(s_clamped, location, [new("value", "1"), new("attribute", "a")], "a");
        reporter.Report(s_clamped, location, [new("value", "1"), new("attribute", "b")], "b");
        reporter.Report(s_other, location, [], "o");
        reporter.Report(s_third, location, [], "p");
        Assert.AreEqual(s_limitReachedCode, sink.Diagnostics[^1].Code);

        MeasureCountedPaths(reporter, location);
        long allocated = MeasureCountedPaths(reporter, location);

        TestContext.WriteLine($"Repeat, per-code-cap and total-cap paths with a key: {allocated} bytes for 30000 reports.");
        Assert.AreEqual(0L, allocated, "With a raise-site key, the message is never formatted for a repeat or a capped diagnostic.");
        Assert.HasCount(3, sink.Diagnostics, "PS0411, PS0412 and PS0502; nothing more.");
    }

    private static long MeasureCountedPaths(DiagnosticsReporter reporter, DiagnosticLocation location)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++)
        {
            reporter.Report(s_clamped, location, [new("value", "2"), new("attribute", "a")], "a"); // repeat
            reporter.Report(s_clamped, location, [new("value", "2"), new("attribute", "c")], "c"); // per-code cap
            reporter.Report(s_third, location, [], "r");                                            // total cap
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [TestMethod]
    [Requirement("NFR-DIA-001")]
    public void EnabledPath_AllocationsArePerDeliveredDiagnosticOnly()
    {
        const int Count = 5_000;
        string[] keys = [.. Enumerable.Range(0, Count).Select(static i => i.ToString(CultureInfo.InvariantCulture))];
        Diagnostic[] prebuilt = [.. keys.Select(static k => Make(message: "Prebuilt " + k + "."))];
        var location = new DiagnosticLocation("/p.xml");

        var descriptorSink = new CollectingDiagnosticsSink(Count);
        var descriptorReporter = new DiagnosticsReporter(descriptorSink, maxPerCode: int.MaxValue, maxTotal: int.MaxValue);
        var prebuiltSink = new CollectingDiagnosticsSink(Count);
        var prebuiltReporter = new DiagnosticsReporter(prebuiltSink, maxPerCode: int.MaxValue, maxTotal: int.MaxValue);
        descriptorReporter.Report(s_other);
        prebuiltReporter.Report(Make(code: "PS0412"));

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Count - 1; i++)
        {
            descriptorReporter.Report(s_clamped, location, [new("value", keys[i]), new("attribute", "a")], keys[i]);
        }

        long descriptorBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Count - 1; i++)
        {
            prebuiltReporter.Report(prebuilt[i]);
        }

        long prebuiltBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        double perDescriptor = descriptorBytes / (double)(Count - 1);
        double perPrebuilt = prebuiltBytes / (double)(Count - 1);
        TestContext.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Enabled path to CollectingDiagnosticsSink: {perDescriptor:F1} bytes per descriptor report (Diagnostic, arguments, message), {perPrebuilt:F1} bytes per prebuilt report (de-duplication set and sink list growth, amortized)."));
        Assert.HasCount(Count, descriptorSink.Diagnostics);
        Assert.HasCount(Count, prebuiltSink.Diagnostics);
        Assert.IsLessThan(1024.0, perDescriptor);
        Assert.IsLessThan(256.0, perPrebuilt);
    }

    // ---------------------------------------------------------------- Report-and-throw (FR-DIA-112)

    [TestMethod]
    [Requirement("FR-DIA-112")]
    public void ReportAndThrow_DeliversTheDiagnosticBeforeThrowing()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var exception = new CorruptDocumentException(DiagnosticCode.Parse("PS0610"), "Broken.");
        Diagnostic diagnostic = Make(severity: DiagnosticSeverity.Error, message: "Broken.");
        int countAtThrow = -1;

        PowerSharpException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() =>
        {
            try
            {
                reporter.ReportAndThrow(diagnostic, exception);
            }
            finally
            {
                countAtThrow = sink.Count;
            }
        });

        Assert.AreSame(exception, thrown);
        Assert.AreEqual(1, countAtThrow);
        Assert.AreSame(diagnostic, sink.Diagnostics.Single());
    }

    [TestMethod]
    [Requirement("FR-DIA-112")]
    public void ReportAndThrow_FromADescriptorFormatsTheMessage()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var location = new DiagnosticLocation("/ppt/presentation.xml", Line: 3);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => reporter.ReportAndThrow(
            s_clamped,
            new ResourceLimitExceededException(LimitIds.MaxSlides, 10, 11),
            location,
            [new("value", "11"), new("attribute", "count")],
            "/slide[11]"));

        Diagnostic delivered = sink.Diagnostics.Single();
        Assert.AreEqual("The value 11 of count was clamped.", delivered.Message);
        Assert.AreSame(location, delivered.Location);
        Assert.AreEqual("/slide[11]", delivered.ElementRef);
        CollectionAssert.AreEqual(
            new KeyValuePair<string, string>[] { new("value", "11"), new("attribute", "count") },
            delivered.Arguments.ToArray());
    }

    [TestMethod]
    [Requirement("FR-DIA-112")]
    public void ReportAndThrow_ThrowsWithTheNullSinkToo()
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);
        var exception = new FeatureNotSupportedException(DiagnosticCode.Parse("PS0102"), "Nope.");

        Assert.AreSame(exception, Assert.ThrowsExactly<FeatureNotSupportedException>(() => reporter.ReportAndThrow(s_clamped, exception)));
        Assert.AreEqual(1, reporter.Complete().Entries.Single().Count);
    }

    // ---------------------------------------------------------------- End of operation (FR-DIA-048)

    [TestMethod]
    [Requirement("FR-DIA-048")]
    public void Complete_FreezesTheSummary()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, maxPerCode: 1);
        reporter.Report(Make(message: "A."));
        reporter.Report(Make(message: "B."));

        DiagnosticSummary first = reporter.Complete();
        reporter.Report(Make(code: "PS0412", message: "C."));
        DiagnosticSummary second = reporter.Complete();

        Assert.AreSame(first, second);
        Assert.HasCount(2, first.Entries, "PS0411 and its PS0501 summary.");
        Assert.HasCount(3, sink.Diagnostics, "A late report still reaches the sink; no second PS0501 is delivered.");
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code == s_suppressedSummaryCode));
    }

    [TestMethod]
    [Requirement("FR-DIA-048")]
    public void Complete_GroupsByCodeInOrdinalOrderWithHighestSeverityAndFirstOccurrence()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        Diagnostic firstOther = Make(code: "PS0412", severity: DiagnosticSeverity.Info, message: "1.");
        reporter.Report(firstOther);
        reporter.Report(Make(code: "PS0412", severity: DiagnosticSeverity.Error, message: "2."));
        reporter.Report(Make(code: "PS0411", message: "3.", occurrences: 4));

        DiagnosticSummary summary = reporter.Complete();

        string[] expected = ["PS0411", "PS0412"];
        CollectionAssert.AreEqual(expected, summary.Entries.Select(static e => e.Code.Value).ToArray());
        Assert.AreEqual(4, summary.Entries[0].Count, "Occurrences of a reported summary are counted.");
        Assert.AreEqual(2, summary.Entries[1].Count);
        Assert.AreEqual(DiagnosticSeverity.Error, summary.Entries[1].Severity);
        Assert.AreSame(firstOther, summary.Entries[1].First);
        Assert.AreEqual(0, summary.Dropped);
    }

    [TestMethod]
    [Requirement("FR-DIA-048")]
    public void Complete_WithNothingReportedIsEmpty()
    {
        DiagnosticSummary summary = new DiagnosticsReporter(DiagnosticsSinks.Null).Complete();

        Assert.IsEmpty(summary.Entries);
        Assert.AreEqual(0, summary.Dropped);
    }

    // ---------------------------------------------------------------- Construction and threading

    [TestMethod]
    public void Constructor_RejectsInvalidArguments()
    {
        IDiagnosticsSink sink = DiagnosticsSinks.Null;
        Assert.ThrowsExactly<ArgumentNullException>(() => new DiagnosticsReporter(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DiagnosticsReporter(sink, maxPerCode: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DiagnosticsReporter(sink, maxTotal: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DiagnosticsReporter(sink, (DiagnosticSeverity)0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DiagnosticsReporter(sink, abortAt: (DiagnosticSeverity)4));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DiagnosticsReporter(sink, severityOverrides: [new(s_clampedCode, (DiagnosticSeverity)9)]));
    }

    [TestMethod]
    public void Constructor_CopiesTheCodeRules()
    {
        var suppressed = new List<DiagnosticCode> { s_clampedCode };
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink(), suppressed: suppressed);
        suppressed.Clear();

        Assert.IsFalse(reporter.IsEnabled(s_clamped));
    }

    [TestMethod]
    [Requirement("FR-DIA-040")]
    public void ReentrantSink_CanReportThroughTheReporter()
    {
        var collected = new CollectingDiagnosticsSink();
        DiagnosticsReporter? reporter = null;
        reporter = new DiagnosticsReporter(DiagnosticsSinks.Callback(d =>
        {
            collected.Report(d);
            if (d.Code == s_clampedCode)
            {
                reporter!.Report(Make(code: "PS0412", message: "Nested."));
            }

            return DiagnosticAction.Continue;
        }));

        reporter.Report(Make(message: "Outer."));

        string[] expected = ["Outer.", "Nested."];
        CollectionAssert.AreEqual(expected, collected.Diagnostics.Select(static d => d.Message).ToArray());
    }

    [TestMethod]
    [Requirement("FR-DIA-040")]
    public void ConcurrentRaising_ReachesTheSinkOneAtATimeAndKeepsCountsExact()
    {
        int inside = 0;
        int overlaps = 0;
        int calls = 0;
        var reporter = new DiagnosticsReporter(
            DiagnosticsSinks.Callback(_ =>
            {
                if (Interlocked.Increment(ref inside) > 1)
                {
                    Interlocked.Increment(ref overlaps);
                }

                calls++;
                Interlocked.Decrement(ref inside);
                return DiagnosticAction.Continue;
            }),
            maxPerCode: 500);

        Parallel.For(0, 8, worker =>
        {
            for (int i = 0; i < 200; i++)
            {
                reporter.Report(Make(message: string.Create(CultureInfo.InvariantCulture, $"{worker}-{i}.")));
            }
        });

        DiagnosticSummary summary = reporter.Complete();
        Assert.AreEqual(0, overlaps);
        Assert.AreEqual(501, calls, "500 deliveries and one PS0501.");
        Assert.AreEqual(1600, summary.Entries.Single(static e => e.Code == s_clampedCode).Count);
        Assert.AreEqual(1100, summary.Dropped);
    }

    // ---------------------------------------------------------------- Helpers

    private static void RaiseSite(DiagnosticsReporter reporter, ref int built)
    {
        // What a raise site does (FR-DIA-049): ask first, format arguments only when somebody wants them.
        if (reporter.IsEnabled(s_clamped))
        {
            built++;
            reporter.Report(s_clamped, arguments: [new("value", MessageText.Invariant(built)), new("attribute", "a")]);
        }
    }

    private static void RaiseOther(DiagnosticsReporter reporter, ref int built)
    {
        if (reporter.IsEnabled(s_otherCode, DiagnosticSeverity.Info))
        {
            built++;
            reporter.Report(s_other);
        }
    }

    private static string Numbered(int i)
    {
        return string.Create(CultureInfo.InvariantCulture, $"Message {i}.");
    }

    private static string? Argument(Diagnostic diagnostic, string name)
    {
        foreach (KeyValuePair<string, string> argument in diagnostic.Arguments)
        {
            if (argument.Key == name)
            {
                return argument.Value;
            }
        }

        return null;
    }

    private static Diagnostic Make(
        string code = "PS0411",
        DiagnosticSeverity severity = DiagnosticSeverity.Warning,
        string message = "A message.",
        DiagnosticLocation? location = null,
        int occurrences = 1)
    {
        return new Diagnostic
        {
            Code = DiagnosticCode.Parse(code),
            Severity = severity,
            Category = DiagnosticCategory.MinorFormattingLoss,
            Message = message,
            Location = location,
            Occurrences = occurrences,
        };
    }
}
