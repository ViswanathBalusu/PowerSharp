// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>
/// Tests of diagnostics telemetry (T05.01.07, FR-DIA-070 to FR-DIA-073, TR-DIA-003): span events and the counter, captured with an
/// <see cref="ActivityListener"/> and a <see cref="MeterListener"/>, including the default without messages and the cost without a
/// listener.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[DoNotParallelize] // Resource: the process-wide ActivitySource and Meter named "PowerSharp"; listeners see every thread.
public sealed class DiagnosticsTelemetryTests
{
    private static readonly DiagnosticDescriptor s_clamped = new(
        DiagnosticCode.Parse("PS0411"),
        "ValueClamped",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.MinorFormattingLoss,
        CompositeFormatTemplate.Parse("The value {value} of {attribute} was clamped."),
        "ps0411");

    private static readonly DiagnosticDescriptor s_other = new(
        DiagnosticCode.Parse("PS0412"),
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

    /// <summary>Gets or sets the test context, for the allocation measurements.</summary>
    public TestContext TestContext { get; set; } = null!;

    // ---------------------------------------------------------------- Names

    [TestMethod]
    [Requirement("FR-DIA-070")]
    [Requirement("FR-DIA-071")]
    public void Names_AreTheStablePublicContract()
    {
        Assert.AreEqual("powersharp.diagnostic", DiagnosticsTelemetry.EventName);
        Assert.AreEqual("powersharp.diagnostics", DiagnosticsTelemetry.CounterName);
        Assert.AreEqual("powersharp.diagnostic.code", DiagnosticsTelemetry.CodeAttribute);
        Assert.AreEqual("powersharp.diagnostic.severity", DiagnosticsTelemetry.SeverityAttribute);
        Assert.AreEqual("powersharp.diagnostic.category", DiagnosticsTelemetry.CategoryAttribute);
        Assert.AreEqual("powersharp.diagnostic.part", DiagnosticsTelemetry.PartAttribute);
        Assert.AreEqual("powersharp.diagnostic.message", DiagnosticsTelemetry.MessageAttribute);
    }

    // ---------------------------------------------------------------- Span events (FR-DIA-070, FR-DIA-072)

    [TestMethod]
    [Requirement("FR-DIA-070")]
    [Requirement("FR-DIA-072")]
    [Requirement("TR-DIA-003")]
    public void DeliveredDiagnostic_AddsASpanEventWithoutTheMessageByDefault()
    {
        using var spans = new SpanCapture();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);

        using (PowerSharpTelemetry.StartLoad("pptx"))
        {
            reporter.Report(
                s_clamped,
                new DiagnosticLocation("/ppt/slides/slide1.xml"),
                [new("value", "secret document text"), new("attribute", "sz")],
                elementRef: "slide[1]/shape[2]");
        }

        ActivityEvent diagnosticEvent = spans.Single().Events.Single();
        Assert.AreEqual("powersharp.diagnostic", diagnosticEvent.Name);
        Dictionary<string, object?> tags = Tags(diagnosticEvent);
        Assert.AreEqual("PS0411", tags["powersharp.diagnostic.code"]);
        Assert.AreEqual("warning", tags["powersharp.diagnostic.severity"]);
        Assert.AreEqual("MinorFormattingLoss", tags["powersharp.diagnostic.category"]);
        Assert.AreEqual("/ppt/slides/slide1.xml", tags["powersharp.diagnostic.part"]);
        Assert.HasCount(4, tags, "Code, severity, category and part; no message, no arguments, no element reference.");
        Assert.IsFalse(tags.Values.Any(static v => v?.ToString()?.Contains("secret", StringComparison.Ordinal) == true));
        Assert.IsFalse(tags.Values.Any(static v => v?.ToString()?.Contains("shape[2]", StringComparison.Ordinal) == true));
    }

    [TestMethod]
    [Requirement("FR-DIA-070")]
    public void DeliveredDiagnostic_WithoutALocation_HasNoPartAttribute()
    {
        using var spans = new SpanCapture();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);

        using (PowerSharpTelemetry.StartLoad())
        {
            reporter.Report(s_other);
        }

        Dictionary<string, object?> tags = Tags(spans.Single().Events.Single());
        Assert.AreEqual("info", tags["powersharp.diagnostic.severity"]);
        Assert.IsFalse(tags.ContainsKey("powersharp.diagnostic.part"));
    }

    [TestMethod]
    [Requirement("FR-DIA-070")]
    [Requirement("FR-DIA-072")]
    public void IncludeMessagesInTelemetry_AddsTheMessage()
    {
        using var spans = new SpanCapture();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null) { IncludeMessagesInTelemetry = true };

        using (PowerSharpTelemetry.StartLoad())
        {
            reporter.Report(s_clamped, arguments: [new("value", "12"), new("attribute", "sz")]);
        }

        Dictionary<string, object?> tags = Tags(spans.Single().Events.Single());
        Assert.AreEqual("The value 12 of sz was clamped.", tags["powersharp.diagnostic.message"]);
        Assert.IsFalse(tags.Keys.Any(static k => k.Contains("argument", StringComparison.Ordinal) || k.Contains("element", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-DIA-070")]
    public void EmitTelemetryFalse_AddsNoEventAndNoMeasurement()
    {
        using var spans = new SpanCapture();
        using var measurements = new MeasurementCapture();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null, maxPerCode: 1) { EmitTelemetry = false };

        using (PowerSharpTelemetry.StartLoad())
        {
            reporter.Report(s_clamped, arguments: [new("value", "1"), new("attribute", "a")], deduplicationKey: "a");
            reporter.Report(s_clamped, arguments: [new("value", "2"), new("attribute", "b")], deduplicationKey: "b"); // capped
        }

        Assert.IsEmpty(spans.Single().Events);
        Assert.IsEmpty(measurements.Diagnostics);
        Assert.IsFalse(reporter.IsEnabled(s_clamped), "Nobody wants the diagnostic: the sink declines it and telemetry is off.");
    }

    [TestMethod]
    [Requirement("FR-DIA-070")]
    [Requirement("FR-DIA-072")]
    public void UnsampledActivity_GetsNoEvent_ButTheCounterStillCounts()
    {
        using var spans = new SpanCapture(ActivitySamplingResult.PropagationData);
        using var measurements = new MeasurementCapture();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);

        using (Activity? activity = PowerSharpTelemetry.StartLoad())
        {
            Assert.IsNotNull(activity);
            Assert.IsFalse(activity.IsAllDataRequested);
            reporter.Report(s_clamped, arguments: [new("value", "1"), new("attribute", "a")]);
        }

        Assert.IsEmpty(spans.Stopped, "An unsampled activity records no data.");
        Assert.HasCount(1, measurements.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-DIA-070")]
    public void NoCurrentActivity_StillCountsAndAddsNoEvent()
    {
        using var spans = new SpanCapture();
        using var measurements = new MeasurementCapture();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);

        reporter.Report(s_other);

        Assert.IsEmpty(spans.Stopped);
        Assert.HasCount(1, measurements.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-DIA-070")]
    public void SuppressedAndBelowMinimumDiagnostics_AreNeitherEventsNorCounted()
    {
        using var spans = new SpanCapture();
        using var measurements = new MeasurementCapture();
        var reporter = new DiagnosticsReporter(
            DiagnosticsSinks.Null,
            DiagnosticSeverity.Warning,
            suppressed: [DiagnosticCode.Parse("PS0411")]);

        using (PowerSharpTelemetry.StartLoad())
        {
            reporter.Report(s_clamped, arguments: [new("value", "1"), new("attribute", "a")]); // suppressed
            reporter.Report(s_other);                                                           // info, below the minimum
        }

        Assert.IsEmpty(spans.Single().Events);
        Assert.IsEmpty(measurements.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-DIA-070")]
    public void RepeatedDiagnostic_IsDeliveredOnceAndSoRecordedOnce()
    {
        using var spans = new SpanCapture();
        using var measurements = new MeasurementCapture();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);

        using (PowerSharpTelemetry.StartLoad())
        {
            reporter.Report(s_other);
            reporter.Report(s_other);
        }

        Assert.HasCount(1, spans.Single().Events);
        Assert.HasCount(1, measurements.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-DIA-070")]
    [Requirement("FR-DIA-112")]
    public void ReportAndThrow_RecordsTheDiagnosticBeforeTheExceptionLeaves()
    {
        using var spans = new SpanCapture();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);

        using (PowerSharpTelemetry.StartLoad())
        {
            Assert.Throws<PowerSharpException>(() =>
                reporter.ReportAndThrow(s_clamped, new PowerSharpException(DiagnosticCode.Parse("PS0411"), "Failed."), arguments: [new("value", "1"), new("attribute", "a")]));
        }

        Assert.AreEqual("PS0411", Tags(spans.Single().Events.Single())["powersharp.diagnostic.code"]);
    }

    // ---------------------------------------------------------------- Counter (FR-DIA-071)

    [TestMethod]
    [Requirement("FR-DIA-071")]
    [Requirement("TR-DIA-003")]
    public void DeliveredDiagnostics_IncrementTheCounterTaggedWithCodeAndSeverity()
    {
        using var measurements = new MeasurementCapture();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);

        reporter.Report(s_clamped, arguments: [new("value", "1"), new("attribute", "a")]);
        reporter.Report(s_clamped, arguments: [new("value", "2"), new("attribute", "b")]);
        reporter.Report(s_other);

        Assert.AreEqual(3L, measurements.Total(code: null));
        Assert.AreEqual(2L, measurements.Total("PS0411"));
        Assert.AreEqual(1L, measurements.Total("PS0412"));
        DiagnosticMeasurement first = measurements.Diagnostics[0];
        Assert.AreEqual("PS0411", first.Code);
        Assert.AreEqual("warning", first.Severity);
        Assert.AreEqual(2, first.TagCount, "Only the code and the severity: no message, no arguments, no part.");
        Assert.AreEqual(1L, first.Value);
    }

    [TestMethod]
    [Requirement("FR-DIA-071")]
    public void SeverityOverride_IsTheSeverityOfTheTag()
    {
        using var measurements = new MeasurementCapture();
        var reporter = new DiagnosticsReporter(
            DiagnosticsSinks.Null,
            severityOverrides: [new(DiagnosticCode.Parse("PS0411"), DiagnosticSeverity.Error)]);

        reporter.Report(s_clamped, arguments: [new("value", "1"), new("attribute", "a")]);

        Assert.AreEqual("error", measurements.Diagnostics.Single().Severity);
    }

    [TestMethod]
    [Requirement("FR-DIA-071")]
    public void CappedDiagnostics_AreCounted_AndSoAreTheCapDiagnostics()
    {
        using var measurements = new MeasurementCapture();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null, maxPerCode: 2, maxTotal: 3);

        for (int i = 0; i < 5; i++)
        {
            string key = i.ToString(CultureInfo.InvariantCulture);
            reporter.Report(s_clamped, arguments: [new("value", key), new("attribute", "a")], deduplicationKey: key);
        }

        // Two delivered, three left out by the per-code cap.
        Assert.AreEqual(5L, measurements.Total("PS0411"));
        reporter.Report(s_other, deduplicationKey: "o1");  // delivered: the third of the operation
        reporter.Report(s_third, deduplicationKey: "o2"); // total cap, PS0502 is delivered once
        reporter.Report(s_third, deduplicationKey: "o3"); // total cap again

        Assert.AreEqual(1L, measurements.Total("PS0412"));
        Assert.AreEqual(2L, measurements.Total("PS0413"), "Both left out by the total cap are counted.");
        Assert.AreEqual(1L, measurements.Total("PS0502"), "The cap diagnostic is a delivered diagnostic.");

        reporter.Complete();
        Assert.AreEqual(1L, measurements.Total("PS0501"), "One summary per capped code at the end of the operation.");
    }

    [TestMethod]
    [Requirement("FR-DIA-071")]
    public void OccurrencesOfADiagnostic_AreCountedTogether()
    {
        using var measurements = new MeasurementCapture();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);

        reporter.Report(new Diagnostic
        {
            Code = DiagnosticCode.Parse("PS0411"),
            Severity = DiagnosticSeverity.Warning,
            Category = DiagnosticCategory.MinorFormattingLoss,
            Message = "Clamped.",
            Occurrences = 7,
        });

        Assert.AreEqual(7L, measurements.Total("PS0411"));
    }

    // ---------------------------------------------------------------- PS0503 (FR-DIA-046)

    [TestMethod]
    [Requirement("FR-DIA-046")]
    [Requirement("FR-DIA-070")]
    public void SinkFailure_IsRecordedThroughTelemetryOnly()
    {
        using var spans = new SpanCapture();
        using var measurements = new MeasurementCapture();
        var delivered = new List<Diagnostic>();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Callback(diagnostic =>
        {
            delivered.Add(diagnostic);
            throw new InvalidOperationException("Sink failure.");
        }));

        using (PowerSharpTelemetry.StartLoad())
        {
            reporter.Report(s_clamped, arguments: [new("value", "1"), new("attribute", "a")]);
        }

        Assert.HasCount(1, delivered);
        ActivityEvent[] events = [.. spans.Single().Events];
        Assert.HasCount(2, events, "The delivered diagnostic and the sink failure.");
        Assert.AreEqual("PS0411", Tags(events[0])["powersharp.diagnostic.code"]);
        Dictionary<string, object?> failure = Tags(events[1]);
        Assert.AreEqual("PS0503", failure["powersharp.diagnostic.code"]);
        Assert.AreEqual("warning", failure["powersharp.diagnostic.severity"]);
        Assert.IsFalse(failure.ContainsKey("powersharp.diagnostic.message"));
        Assert.AreEqual(1L, measurements.Total("PS0503"));
    }

    // ---------------------------------------------------------------- IsEnabled and cost (FR-DIA-049, FR-DIA-072)

    [TestMethod]
    [Requirement("FR-DIA-072")]
    [Requirement("FR-DIA-049")]
    public void IsEnabled_TurnsTrueWhileAListenerIsAttached_AndRespectsTheRules()
    {
        var reporter = new DiagnosticsReporter(
            DiagnosticsSinks.Null,
            DiagnosticSeverity.Warning,
            suppressed: [DiagnosticCode.Parse("PS0413")]);
        Assert.IsFalse(reporter.IsEnabled(s_clamped), "No listener, a sink that wants nothing.");

        using (new MeasurementCapture())
        {
            Assert.IsTrue(reporter.IsEnabled(s_clamped), "The counter has a listener.");
            Assert.IsFalse(reporter.IsEnabled(s_other), "Info is below the minimum severity.");
            Assert.IsFalse(reporter.IsEnabled(DiagnosticCode.Parse("PS0413"), DiagnosticSeverity.Error), "Suppressed.");
            Assert.IsFalse(new DiagnosticsReporter(DiagnosticsSinks.Null) { EmitTelemetry = false }.IsEnabled(s_clamped));
        }

        Assert.IsFalse(reporter.IsEnabled(s_clamped), "The listener is gone.");

        using (new SpanCapture())
        {
            Assert.IsFalse(reporter.IsEnabled(s_clamped), "A listener on the source alone is not enough: no activity is recording.");
            using (PowerSharpTelemetry.StartLoad())
            {
                Assert.IsTrue(reporter.IsEnabled(s_clamped), "The current activity records.");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-072")]
    public void WithoutAListener_NothingIsAllocatedForTelemetry()
    {
        const int Count = 5_000;
        string[] keys = [.. Enumerable.Range(0, Count).Select(static i => i.ToString(CultureInfo.InvariantCulture))];
        Diagnostic[] prebuilt = [.. keys.Select(static k => MakeDiagnostic("PS0411", "Prebuilt " + k + "."))];
        Assert.IsFalse(NoListenerIsAttached());

        // The same operations with telemetry on and off: any difference in bytes is what telemetry costs without a listener. The
        // smallest of several runs is compared, because one-time work (tiered compilation, static initialization) can only add bytes.
        long off = SmallestOf(() => MeasureDelivered(prebuilt, emitTelemetry: false));
        long on = SmallestOf(() => MeasureDelivered(prebuilt, emitTelemetry: true));
        long cappedOn = SmallestOf(() => MeasureCapped(emitTelemetry: true));
        long cappedOff = SmallestOf(() => MeasureCapped(emitTelemetry: false));

        TestContext.WriteLine($"Delivered path, {Count} diagnostics to the Null sink: {off} bytes without telemetry, {on} bytes with telemetry and no listener. Capped path, 30000 reports: {cappedOff} and {cappedOn} bytes.");
        Assert.AreEqual(off, on, "Telemetry without a listener allocates nothing on the delivered path.");
        Assert.AreEqual(0L, cappedOn, "Capped diagnostics with a raise-site key allocate nothing, with telemetry on and no listener.");
        Assert.AreEqual(0L, cappedOff);
    }

    private static long SmallestOf(Func<long> measure)
    {
        long smallest = long.MaxValue;
        for (int run = 0; run < 5; run++)
        {
            smallest = Math.Min(smallest, measure());
        }

        return smallest;
    }

    private static long MeasureDelivered(Diagnostic[] prebuilt, bool emitTelemetry)
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null, maxPerCode: int.MaxValue, maxTotal: int.MaxValue) { EmitTelemetry = emitTelemetry };
        reporter.Report(MakeDiagnostic("PS0412", "Warm-up."));
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < prebuilt.Length; i++)
        {
            reporter.Report(prebuilt[i]);
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static long MeasureCapped(bool emitTelemetry)
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null, maxPerCode: 1, maxTotal: 2) { EmitTelemetry = emitTelemetry };
        var location = new DiagnosticLocation("/p.xml");
        reporter.Report(s_clamped, location, [new("value", "1"), new("attribute", "a")], "a");
        reporter.Report(s_clamped, location, [new("value", "1"), new("attribute", "b")], "b"); // per-code cap
        reporter.Report(s_other, location, [], "o");
        reporter.Report(s_third, location, [], "p");                   // total cap, PS0502
        for (int i = 0; i < 1_000; i++)
        {
            reporter.Report(s_clamped, location, [new("value", "2"), new("attribute", "c")], "c");
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++)
        {
            reporter.Report(s_clamped, location, [new("value", "2"), new("attribute", "c")], "c"); // per-code cap
            reporter.Report(s_third, location, [], "r");                   // total cap
            reporter.Report(s_clamped, location, [new("value", "2"), new("attribute", "a")], "a"); // repeat
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    // ---------------------------------------------------------------- Exceptions (FR-DIA-073)

    [TestMethod]
    [Requirement("FR-DIA-073")]
    [Requirement("FR-DIA-072")]
    public void RecordException_FollowsTheExceptionEventConventions_WithoutTheMessageByDefault()
    {
        using var spans = new SpanCapture();

        using (Activity? activity = PowerSharpTelemetry.StartLoad("pptx"))
        {
            DiagnosticsTelemetry.RecordException(
                activity,
                new CorruptDocumentException(DiagnosticCode.Parse("PS0610"), "secret document text"),
                DiagnosticCode.Parse("PS0411"));
        }

        Activity span = spans.Single();
        Assert.AreEqual(ActivityStatusCode.Error, span.Status);
        ActivityEvent exceptionEvent = span.Events.Single();
        Assert.AreEqual("exception", exceptionEvent.Name);
        Dictionary<string, object?> tags = Tags(exceptionEvent);
        Assert.AreEqual(typeof(CorruptDocumentException).FullName, tags["exception.type"]);
        Assert.AreEqual("PS0411", tags["powersharp.diagnostic.code"]);
        Assert.HasCount(2, tags, "No exception.message and no exception.stacktrace.");
    }

    [TestMethod]
    [Requirement("FR-DIA-073")]
    public void RecordException_WithMessages_AddsMessageAndStackTrace()
    {
        using var spans = new SpanCapture();

        using (Activity? activity = PowerSharpTelemetry.StartLoad())
        {
            DiagnosticsTelemetry.RecordException(activity, new InvalidOperationException("The message."), includeMessages: true);
        }

        Dictionary<string, object?> tags = Tags(spans.Single().Events.Single());
        Assert.AreEqual("The message.", tags["exception.message"]);
        StringAssert.Contains((string)tags["exception.stacktrace"]!, "InvalidOperationException");
        Assert.IsFalse(tags.ContainsKey("powersharp.diagnostic.code"), "No code is known for a foreign exception.");
    }

    [TestMethod]
    [Requirement("FR-DIA-073")]
    public void RecordException_AbortedException_UsesTheCodeOfItsDiagnostic()
    {
        using var spans = new SpanCapture();
        Diagnostic cause = MakeDiagnostic("PS0411", "Clamped.");

        using (Activity? activity = PowerSharpTelemetry.StartLoad())
        {
            DiagnosticsTelemetry.RecordException(activity, new DiagnosticAbortedException(cause));
        }

        Assert.AreEqual("PS0411", Tags(spans.Single().Events.Single())["powersharp.diagnostic.code"]);
    }

    [TestMethod]
    [Requirement("FR-DIA-073")]
    public void RecordException_NoActivityUnrecordedActivityAndNullException_AreHandled()
    {
        using var spans = new SpanCapture(ActivitySamplingResult.PropagationData);

        DiagnosticsTelemetry.RecordException(null, new InvalidOperationException("x"));
        using (Activity? activity = PowerSharpTelemetry.StartLoad())
        {
            Assert.IsNotNull(activity);
            DiagnosticsTelemetry.RecordException(activity, new InvalidOperationException("x"));
            Assert.IsEmpty(activity.Events);
            Assert.AreEqual(ActivityStatusCode.Unset, activity.Status);
        }

        Assert.Throws<ArgumentNullException>(() => DiagnosticsTelemetry.RecordException(null, null!));
    }

    // ---------------------------------------------------------------- Helpers

    private static bool NoListenerIsAttached()
    {
        // The reporter's answer for a sink that wants nothing is true exactly while telemetry has a listener.
        return new DiagnosticsReporter(DiagnosticsSinks.Null).IsEnabled(s_clamped);
    }

    private static Diagnostic MakeDiagnostic(string code, string message)
    {
        return new Diagnostic
        {
            Code = DiagnosticCode.Parse(code),
            Severity = DiagnosticSeverity.Warning,
            Category = DiagnosticCategory.MinorFormattingLoss,
            Message = message,
        };
    }

    private static Dictionary<string, object?> Tags(ActivityEvent activityEvent)
    {
        var tags = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, object?> tag in activityEvent.Tags)
        {
            tags.Add(tag.Key, tag.Value);
        }

        return tags;
    }

    private sealed class SpanCapture : IDisposable
    {
        private readonly List<Activity> _stopped = [];
        private readonly ActivityListener _listener;

        public SpanCapture(ActivitySamplingResult sampling = ActivitySamplingResult.AllDataAndRecorded)
        {
            _listener = new ActivityListener
            {
                ShouldListenTo = static source => source.Name == "PowerSharp",
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => sampling,
                ActivityStopped = activity =>
                {
                    if (activity.IsAllDataRequested)
                    {
                        lock (_stopped)
                        {
                            _stopped.Add(activity);
                        }
                    }
                },
            };
            ActivitySource.AddActivityListener(_listener);
        }

        public IReadOnlyList<Activity> Stopped
        {
            get
            {
                lock (_stopped)
                {
                    return [.. _stopped];
                }
            }
        }

        public Activity Single()
        {
            lock (_stopped)
            {
                Assert.HasCount(1, _stopped);
                return _stopped[0];
            }
        }

        public void Dispose()
        {
            _listener.Dispose();
        }
    }

    private readonly record struct DiagnosticMeasurement(long Value, string? Code, string? Severity, int TagCount);

    private sealed class MeasurementCapture : IDisposable
    {
        private readonly MeterListener _listener = new();
        private readonly List<DiagnosticMeasurement> _measurements = [];

        public MeasurementCapture()
        {
            _ = PowerSharpTelemetry.Meter;
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == "PowerSharp" && instrument.Name == DiagnosticsTelemetry.CounterName)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            };
            _listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
            {
                string? code = null;
                string? severity = null;
                foreach (KeyValuePair<string, object?> tag in tags)
                {
                    if (tag.Key == DiagnosticsTelemetry.CodeAttribute)
                    {
                        code = (string?)tag.Value;
                    }
                    else if (tag.Key == DiagnosticsTelemetry.SeverityAttribute)
                    {
                        severity = (string?)tag.Value;
                    }
                }

                lock (_measurements)
                {
                    _measurements.Add(new DiagnosticMeasurement(value, code, severity, tags.Length));
                }
            });
            _listener.Start();
        }

        public IReadOnlyList<DiagnosticMeasurement> Diagnostics
        {
            get
            {
                lock (_measurements)
                {
                    return [.. _measurements];
                }
            }
        }

        public long Total(string? code)
        {
            return Diagnostics.Where(m => code is null || m.Code == code).Sum(static m => m.Value);
        }

        public void Dispose()
        {
            _listener.Dispose();
        }
    }
}
