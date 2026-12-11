// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>
/// Tests of <see cref="DiagnosticsOptions"/> (T05.01.04, FR-DIA-060 to FR-DIA-063): defaults, the Strict preset, validation, <c>with</c>
/// copies, and how the options configure the reporter, including override precedence under suppression and the telemetry flags.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[DoNotParallelize] // The telemetry tests listen to the process-wide ActivitySource named "PowerSharp".
public sealed class DiagnosticsOptionsTests
{
    private static readonly DiagnosticCode s_clampedCode = DiagnosticCode.Parse("PS0411");
    private static readonly DiagnosticCode s_otherCode = DiagnosticCode.Parse("PS0412");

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

    // ---- Defaults ----

    [TestMethod]
    [Requirement("FR-DIA-060")]
    public void Defaults_MatchSpec05Section31()
    {
        var options = new DiagnosticsOptions();

        Assert.AreSame(DiagnosticsSinks.Null, options.Sink);
        Assert.AreEqual(DiagnosticSeverity.Info, options.MinimumSeverity);
        Assert.AreEqual(100, options.MaxPerCode);
        Assert.AreEqual(10_000, options.MaxTotal);
        Assert.IsNotNull(options.Suppressed);
        Assert.IsEmpty(options.Suppressed);
        Assert.IsNotNull(options.SeverityOverrides);
        Assert.IsEmpty(options.SeverityOverrides);
        Assert.IsNull(options.AbortAt);
        Assert.IsTrue(options.EmitTelemetry);
        Assert.IsFalse(options.IncludeMessagesInTelemetry);
    }

    [TestMethod]
    [Requirement("FR-DIA-060")]
    public void Default_IsEqualToANewRecord()
    {
        Assert.AreEqual(new DiagnosticsOptions(), DiagnosticsOptions.Default);
    }

    [TestMethod]
    [Requirement("FR-DIA-063")]
    public void Strict_DeliversEverythingAndAbortsAtWarning()
    {
        DiagnosticsOptions strict = DiagnosticsOptions.Strict;

        Assert.AreEqual(DiagnosticSeverity.Info, strict.MinimumSeverity);
        Assert.AreEqual(DiagnosticSeverity.Warning, strict.AbortAt);
        Assert.AreEqual(DiagnosticsOptions.Default with { AbortAt = DiagnosticSeverity.Warning }, strict);
        Assert.IsNull(DiagnosticsOptions.Default.AbortAt, "The preset is a separate instance; Default stays lenient.");
        strict.Validate();
    }

    // ---- With copies and equality ----

    [TestMethod]
    [Requirement("FR-DIA-060")]
    public void With_CopiesAndLeavesTheOriginalUnchanged()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsOptions original = DiagnosticsOptions.Default;

        DiagnosticsOptions copy = original with
        {
            Sink = sink,
            MinimumSeverity = DiagnosticSeverity.Warning,
            MaxPerCode = 5,
            MaxTotal = 50,
            AbortAt = DiagnosticSeverity.Error,
            EmitTelemetry = false,
            IncludeMessagesInTelemetry = true,
        };

        Assert.AreNotSame(original, copy);
        Assert.AreSame(sink, copy.Sink);
        Assert.AreEqual(DiagnosticSeverity.Warning, copy.MinimumSeverity);
        Assert.AreEqual(5, copy.MaxPerCode);
        Assert.AreEqual(50, copy.MaxTotal);
        Assert.AreEqual(DiagnosticSeverity.Error, copy.AbortAt);
        Assert.IsFalse(copy.EmitTelemetry);
        Assert.IsTrue(copy.IncludeMessagesInTelemetry);
        Assert.AreSame(DiagnosticsSinks.Null, original.Sink);
        Assert.AreEqual(DiagnosticSeverity.Info, original.MinimumSeverity);
        Assert.AreEqual(100, original.MaxPerCode);
        Assert.AreEqual(10_000, original.MaxTotal);
        Assert.IsNull(original.AbortAt);
        Assert.IsTrue(original.EmitTelemetry);
        Assert.IsFalse(original.IncludeMessagesInTelemetry);
    }

    [TestMethod]
    [Requirement("FR-DIA-060")]
    public void With_CodeSets_KeepTheOtherMembers()
    {
        var suppressed = new HashSet<DiagnosticCode> { s_clampedCode };
        var overrides = new Dictionary<DiagnosticCode, DiagnosticSeverity> { [s_otherCode] = DiagnosticSeverity.Error };

        DiagnosticsOptions copy = DiagnosticsOptions.Strict with { Suppressed = suppressed, SeverityOverrides = overrides };

        Assert.AreSame(suppressed, copy.Suppressed);
        Assert.AreSame(overrides, copy.SeverityOverrides);
        Assert.AreEqual(DiagnosticSeverity.Warning, copy.AbortAt);
        Assert.IsEmpty(DiagnosticsOptions.Strict.Suppressed);
        Assert.IsEmpty(DiagnosticsOptions.Strict.SeverityOverrides);
    }

    [TestMethod]
    [Requirement("FR-DIA-060")]
    public void Equality_ComparesTheScalarMembers()
    {
        Assert.AreEqual(new DiagnosticsOptions { MaxPerCode = 7 }, new DiagnosticsOptions { MaxPerCode = 7 });
        Assert.AreNotEqual(new DiagnosticsOptions { MaxPerCode = 7 }, new DiagnosticsOptions { MaxPerCode = 8 });
        Assert.AreNotEqual(new DiagnosticsOptions(), new DiagnosticsOptions { EmitTelemetry = false });
    }

    // ---- Validation ----

    [TestMethod]
    [Requirement("FR-DIA-061")]
    public void Validate_DefaultsAndBoundaryValues_DoNotThrow()
    {
        new DiagnosticsOptions().Validate();
        new DiagnosticsOptions { MaxPerCode = 1, MaxTotal = 1 }.Validate();
        new DiagnosticsOptions { MaxPerCode = int.MaxValue, MaxTotal = int.MaxValue }.Validate();
        new DiagnosticsOptions { MinimumSeverity = DiagnosticSeverity.Error, AbortAt = DiagnosticSeverity.Info }.Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-061")]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void Validate_MaxPerCodeBelowOne_ThrowsNamingTheProperty(int value)
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(new DiagnosticsOptions { MaxPerCode = value }.Validate);

        Assert.AreEqual("MaxPerCode", thrown.ParamName);
        StringAssert.Contains(thrown.Message, "at least 1", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-DIA-061")]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void Validate_MaxTotalBelowOne_ThrowsNamingTheProperty(int value)
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(new DiagnosticsOptions { MaxTotal = value }.Validate);

        Assert.AreEqual("MaxTotal", thrown.ParamName);
        StringAssert.Contains(thrown.Message, "at least 1", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-DIA-061")]
    [DataRow("PSA0401")]
    [DataRow("PSA3801")]
    [DataRow("PSL3801")]
    [DataRow("PSL0601")]
    public void Validate_OverrideForOperationErrorOrLintCode_Throws(string code)
    {
        var options = new DiagnosticsOptions
        {
            SeverityOverrides = new Dictionary<DiagnosticCode, DiagnosticSeverity> { [DiagnosticCode.Parse(code)] = DiagnosticSeverity.Info },
        };

        ArgumentException thrown = Assert.Throws<ArgumentException>(options.Validate);

        Assert.AreEqual("SeverityOverrides", thrown.ParamName);
        StringAssert.Contains(thrown.Message, code, StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-DIA-061")]
    public void Validate_OverrideForDiagnosticCodes_IsAllowedInBothDirections()
    {
        var options = new DiagnosticsOptions
        {
            SeverityOverrides = new Dictionary<DiagnosticCode, DiagnosticSeverity>
            {
                [s_clampedCode] = DiagnosticSeverity.Error,
                [s_otherCode] = DiagnosticSeverity.Info,
            },
        };

        options.Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-061")]
    public void Validate_SuppressingOperationErrorOrLintCodes_IsNotRejected()
    {
        var options = new DiagnosticsOptions
        {
            Suppressed = new HashSet<DiagnosticCode> { DiagnosticCode.Parse("PSA0401"), DiagnosticCode.Parse("PSL3801") },
        };

        options.Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-061")]
    public void Validate_NullMembers_ThrowNamingTheProperty()
    {
        (DiagnosticsOptions Options, string Name)[] cases =
        [
            (new DiagnosticsOptions { Sink = null! }, "Sink"),
            (new DiagnosticsOptions { Suppressed = null! }, "Suppressed"),
            (new DiagnosticsOptions { SeverityOverrides = null! }, "SeverityOverrides"),
        ];

        foreach ((DiagnosticsOptions options, string name) in cases)
        {
            ArgumentException thrown = Assert.Throws<ArgumentException>(options.Validate);

            Assert.AreEqual(name, thrown.ParamName, name);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-061")]
    public void Validate_UndefinedSeverities_ThrowNamingTheProperty()
    {
        const DiagnosticSeverity Undefined = (DiagnosticSeverity)0;
        (DiagnosticsOptions Options, string Name)[] cases =
        [
            (new DiagnosticsOptions { MinimumSeverity = Undefined }, "MinimumSeverity"),
            (new DiagnosticsOptions { MinimumSeverity = (DiagnosticSeverity)4 }, "MinimumSeverity"),
            (new DiagnosticsOptions { AbortAt = Undefined }, "AbortAt"),
            (
                new DiagnosticsOptions
                {
                    SeverityOverrides = new Dictionary<DiagnosticCode, DiagnosticSeverity> { [s_clampedCode] = (DiagnosticSeverity)99 },
                },
                "SeverityOverrides"),
        ];

        foreach ((DiagnosticsOptions options, string name) in cases)
        {
            ArgumentException thrown = Assert.Throws<ArgumentException>(options.Validate);

            Assert.AreEqual(name, thrown.ParamName, name);
        }
    }

    // ---- The reporter created from the options ----

    [TestMethod]
    [Requirement("FR-DIA-060")]
    public void CreateReporter_InvalidOptions_Throws()
    {
        var options = new DiagnosticsOptions { MaxTotal = 0 };

        ArgumentException thrown = Assert.Throws<ArgumentException>(() => options.CreateReporter());

        Assert.AreEqual("MaxTotal", thrown.ParamName);
    }

    [TestMethod]
    [Requirement("FR-DIA-060")]
    public void CreateReporter_DefaultOptions_DiscardsEverythingAndDeliversNothingToTheNullSink()
    {
        DiagnosticsReporter reporter = DiagnosticsOptions.Default.CreateReporter();

        Assert.IsTrue(reporter.EmitTelemetry);
        Assert.IsFalse(reporter.IncludeMessagesInTelemetry);
        reporter.Report(s_clamped);

        Assert.IsFalse(reporter.IsAborted);
        DiagnosticSummary summary = reporter.Complete();
        Assert.AreEqual(s_clampedCode, summary.Entries.Single().Code);
    }

    [TestMethod]
    [Requirement("FR-DIA-060")]
    public void CreateReporter_UsesSinkMinimumSeverityAndCaps()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with
        {
            Sink = sink,
            MinimumSeverity = DiagnosticSeverity.Warning,
            MaxPerCode = 2,
        }).CreateReporter();

        reporter.Report(s_other);
        for (int i = 0; i < 4; i++)
        {
            reporter.Report(s_clamped, deduplicationKey: "k" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        DiagnosticSummary summary = reporter.Complete();

        Assert.AreEqual(2, sink.Diagnostics.Count(static d => d.Code == s_clampedCode), "Per-code cap of 2.");
        Assert.AreEqual(0, sink.Diagnostics.Count(static d => d.Code == s_otherCode), "Info is below the minimum severity.");
        Assert.AreEqual(0, sink.Diagnostics.Count(static d => d.Code.Value == "PS0501"), "The info-level PS0501 summary is below the minimum severity.");
        Assert.AreEqual(3, summary.Dropped, "One info diagnostic below the minimum and two over the cap.");
    }

    [TestMethod]
    [Requirement("FR-DIA-060")]
    public void CreateReporter_MaxPerCode_DeliversOneSummaryWhenTheOperationEnds()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with { Sink = sink, MaxPerCode = 1 }).CreateReporter();

        reporter.Report(s_clamped, deduplicationKey: "a");
        reporter.Report(s_clamped, deduplicationKey: "b");
        reporter.Complete();

        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code == s_clampedCode));
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS0501"));
    }

    [TestMethod]
    [Requirement("FR-DIA-060")]
    public void CreateReporter_MaxTotal_DeliversPs0502OnceAndDropsTheRest()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with { Sink = sink, MaxTotal = 1 }).CreateReporter();

        reporter.Report(s_clamped, deduplicationKey: "a");
        reporter.Report(s_clamped, deduplicationKey: "b");
        reporter.Report(s_clamped, deduplicationKey: "c");

        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code == s_clampedCode));
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS0502"));
    }

    [TestMethod]
    [Requirement("FR-DIA-063")]
    public void CreateReporter_Strict_AbortsAtTheFirstWarningButNotAtInfo()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Strict with { Sink = sink }).CreateReporter();

        reporter.Report(s_other);
        Assert.IsFalse(reporter.IsAborted);
        reporter.ThrowIfAborted();

        reporter.Report(s_clamped);

        Assert.IsTrue(reporter.IsAborted);
        DiagnosticAbortedException thrown = Assert.Throws<DiagnosticAbortedException>(reporter.ThrowIfAborted);
        Assert.AreEqual(s_clampedCode, thrown.Diagnostic.Code);
    }

    [TestMethod]
    [Requirement("FR-DIA-060")]
    public void CreateReporter_AbortAtNull_NeverAbortsOnSeverityAlone()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with { Sink = sink }).CreateReporter();

        reporter.Report(DiagnosticWithSeverity(DiagnosticSeverity.Error));

        Assert.IsFalse(reporter.IsAborted);
    }

    // ---- Suppression and overrides (FR-DIA-062) ----

    [TestMethod]
    [Requirement("FR-DIA-062")]
    public void Override_RaisesSeverity()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with
        {
            Sink = sink,
            SeverityOverrides = new Dictionary<DiagnosticCode, DiagnosticSeverity> { [s_clampedCode] = DiagnosticSeverity.Error },
        }).CreateReporter();

        reporter.Report(s_clamped);

        Assert.AreEqual(DiagnosticSeverity.Error, sink.Diagnostics.Single().Severity);
    }

    [TestMethod]
    [Requirement("FR-DIA-062")]
    public void Override_LowersSeverity_AndMinimumSeverityThenSeesTheLoweredValue()
    {
        var sink = new CollectingDiagnosticsSink();
        var overrides = new Dictionary<DiagnosticCode, DiagnosticSeverity> { [s_clampedCode] = DiagnosticSeverity.Info };

        DiagnosticsReporter lowered = (DiagnosticsOptions.Default with { Sink = sink, SeverityOverrides = overrides }).CreateReporter();
        lowered.Report(s_clamped);
        Assert.AreEqual(DiagnosticSeverity.Info, sink.Diagnostics.Single().Severity);

        var filteredSink = new CollectingDiagnosticsSink();
        DiagnosticsReporter filtered = (DiagnosticsOptions.Default with
        {
            Sink = filteredSink,
            SeverityOverrides = overrides,
            MinimumSeverity = DiagnosticSeverity.Warning,
        }).CreateReporter();
        filtered.Report(s_clamped);
        Assert.IsEmpty(filteredSink.Diagnostics, "A warning lowered to info falls below the minimum severity.");
    }

    [TestMethod]
    [Requirement("FR-DIA-062")]
    public void Override_RaisedToAbortThreshold_Aborts()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with
        {
            Sink = sink,
            AbortAt = DiagnosticSeverity.Error,
            SeverityOverrides = new Dictionary<DiagnosticCode, DiagnosticSeverity> { [s_clampedCode] = DiagnosticSeverity.Error },
        }).CreateReporter();

        reporter.Report(s_clamped);

        Assert.IsTrue(reporter.IsAborted);
    }

    [TestMethod]
    [Requirement("FR-DIA-062")]
    public void Suppression_TakesPrecedenceOverAnOverrideForTheSameCode()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsOptions options = DiagnosticsOptions.Default with
        {
            Sink = sink,
            AbortAt = DiagnosticSeverity.Error,
            Suppressed = new HashSet<DiagnosticCode> { s_clampedCode },
            SeverityOverrides = new Dictionary<DiagnosticCode, DiagnosticSeverity>
            {
                [s_clampedCode] = DiagnosticSeverity.Error,
                [s_otherCode] = DiagnosticSeverity.Warning,
            },
        };
        options.Validate();
        DiagnosticsReporter reporter = options.CreateReporter();

        reporter.Report(s_clamped);
        reporter.Report(s_other);

        Diagnostic delivered = sink.Diagnostics.Single();
        Assert.AreEqual(s_otherCode, delivered.Code, "The suppressed code is not delivered, whatever its override.");
        Assert.AreEqual(DiagnosticSeverity.Warning, delivered.Severity, "The override of an unsuppressed code still applies.");
        Assert.IsFalse(reporter.IsAborted, "A suppressed diagnostic neither aborts nor reaches the sink at its overridden severity.");
        Assert.IsFalse(reporter.IsEnabled(s_clampedCode, DiagnosticSeverity.Warning));
        Assert.IsTrue(reporter.IsEnabled(s_otherCode, DiagnosticSeverity.Info));

        DiagnosticSummary summary = reporter.Complete();
        Assert.AreEqual(1, summary.Dropped, "The suppressed diagnostic is only counted.");
        Assert.AreEqual(1, summary.Entries.Single(static e => e.Code == s_clampedCode).Count);
    }

    // ---- Telemetry flags (FR-DIA-070, FR-DIA-072) ----

    [TestMethod]
    [Requirement("FR-DIA-070")]
    [Requirement("FR-DIA-072")]
    public void CreateReporter_TelemetryFlags_ConfigureTheReporter()
    {
        DiagnosticsReporter defaults = DiagnosticsOptions.Default.CreateReporter();
        Assert.IsTrue(defaults.EmitTelemetry);
        Assert.IsFalse(defaults.IncludeMessagesInTelemetry);

        DiagnosticsReporter configured = (DiagnosticsOptions.Default with { EmitTelemetry = false, IncludeMessagesInTelemetry = true }).CreateReporter();
        Assert.IsFalse(configured.EmitTelemetry);
        Assert.IsTrue(configured.IncludeMessagesInTelemetry);
    }

    [TestMethod]
    [Requirement("FR-DIA-070")]
    [Requirement("FR-DIA-072")]
    public void Telemetry_MessageIsAddedOnlyWithIncludeMessagesInTelemetry()
    {
        Assert.IsFalse(HasMessageAttribute(DiagnosticsOptions.Default));
        Assert.IsTrue(HasMessageAttribute(DiagnosticsOptions.Default with { IncludeMessagesInTelemetry = true }));
    }

    [TestMethod]
    [Requirement("FR-DIA-070")]
    public void Telemetry_EmitTelemetryFalse_AddsNoSpanEvent()
    {
        Assert.AreEqual(1, CountEvents(DiagnosticsOptions.Default));
        Assert.AreEqual(0, CountEvents(DiagnosticsOptions.Default with { EmitTelemetry = false }));
    }

    private static Diagnostic DiagnosticWithSeverity(DiagnosticSeverity severity)
    {
        return new Diagnostic
        {
            Code = s_clampedCode,
            Severity = severity,
            Category = DiagnosticCategory.MinorFormattingLoss,
            Message = "A problem.",
        };
    }

    private static bool HasMessageAttribute(DiagnosticsOptions options)
    {
        List<Activity> stopped = RunWithRecordedActivity(options);
        return stopped.Single().Events.Single().Tags.Any(static tag => tag.Key == DiagnosticsTelemetry.MessageAttribute);
    }

    private static int CountEvents(DiagnosticsOptions options)
    {
        List<Activity> stopped = RunWithRecordedActivity(options);
        return stopped.Single().Events.Count();
    }

    private static List<Activity> RunWithRecordedActivity(DiagnosticsOptions options)
    {
        var stopped = new List<Activity>();
        using var source = new ActivitySource("PowerSharp");
        using var listener = new ActivityListener
        {
            ShouldListenTo = static s => s.Name == "PowerSharp",
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                lock (stopped)
                {
                    stopped.Add(activity);
                }
            },
        };
        ActivitySource.AddActivityListener(listener);

        DiagnosticsReporter reporter = options.CreateReporter();
        using (Activity? activity = source.StartActivity("test.operation"))
        {
            Assert.IsNotNull(activity, "The listener samples every activity.");
            reporter.Report(s_clamped, arguments: [new("value", "9"), new("attribute", "sz")]);
        }

        lock (stopped)
        {
            return [.. stopped];
        }
    }
}
