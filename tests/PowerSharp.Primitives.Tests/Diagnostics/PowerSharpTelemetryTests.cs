// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Diagnostics.Metrics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>Tests of the shared <c>ActivitySource</c> and <c>Meter</c> (T01.08.03, FR-ARC-085, spec 01 section 11).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ARC-085")]
[DoNotParallelize] // Resource: the process-wide ActivitySource and Meter named "PowerSharp"; listeners see every thread, and one test asserts that none is attached.
public sealed class PowerSharpTelemetryTests
{
    [TestMethod]
    public void SourceAndMeter_Names_AreBothPowerSharp()
    {
        Assert.AreEqual("PowerSharp", PowerSharpTelemetry.SourceName);
        Assert.AreEqual("PowerSharp", PowerSharpTelemetry.ActivitySource.Name);
        Assert.AreEqual("PowerSharp", PowerSharpTelemetry.Meter.Name);
    }

    // ---- Spans ----

    [TestMethod]
    public void StartLoad_WithListener_CapturesSpanWithFormatTag()
    {
        using var capture = new SpanCapture();

        using (Activity? activity = PowerSharpTelemetry.StartLoad("pptx"))
        {
            Assert.IsNotNull(activity);
            PowerSharpTelemetry.SetPageCount(activity, 12);
        }

        Activity span = capture.Single();
        Assert.AreEqual("powersharp.load", span.OperationName);
        Assert.AreEqual("PowerSharp", span.Source.Name);
        Assert.AreEqual("pptx", span.GetTagItem("powersharp.format"));
        Assert.AreEqual(12, span.GetTagItem("powersharp.page_count"));
    }

    [TestMethod]
    public void StartSave_WithoutFormat_SetsNoFormatTagUntilItIsKnown()
    {
        using var capture = new SpanCapture();

        using (Activity? activity = PowerSharpTelemetry.StartSave())
        {
            Assert.IsNull(activity!.GetTagItem(PowerSharpTelemetry.TagNames.Format));
            PowerSharpTelemetry.SetFormat(activity, "odp");
        }

        Activity span = capture.Single();
        Assert.AreEqual("powersharp.save", span.OperationName);
        Assert.AreEqual("odp", span.GetTagItem("powersharp.format"));
    }

    [TestMethod]
    public void StartRenderPage_WithBackend_CapturesPageIndexAndBackend()
    {
        using var capture = new SpanCapture();

        using (PowerSharpTelemetry.StartRenderPage(3, "managed"))
        {
        }

        Activity span = capture.Single();
        Assert.AreEqual("powersharp.render.page", span.OperationName);
        Assert.AreEqual(3, span.GetTagItem("powersharp.page_index"));
        Assert.AreEqual("managed", span.GetTagItem("powersharp.render.backend"));
    }

    [TestMethod]
    public void SetBackend_AfterStart_SetsTheBackendTag()
    {
        using var capture = new SpanCapture();

        using (Activity? activity = PowerSharpTelemetry.StartRenderPage(0))
        {
            PowerSharpTelemetry.SetBackend(activity, "native");
        }

        Assert.AreEqual("native", capture.Single().GetTagItem("powersharp.render.backend"));
    }

    [TestMethod]
    public void StartExportPage_CapturesFormatAndPageIndex()
    {
        using var capture = new SpanCapture();

        using (PowerSharpTelemetry.StartExportPage("pdf", 7))
        {
        }

        Activity span = capture.Single();
        Assert.AreEqual("powersharp.export.page", span.OperationName);
        Assert.AreEqual("pdf", span.GetTagItem("powersharp.format"));
        Assert.AreEqual(7, span.GetTagItem("powersharp.page_index"));
    }

    [TestMethod]
    public void StartFontResolution_CapturesFamily()
    {
        using var capture = new SpanCapture();

        using (PowerSharpTelemetry.StartFontResolution("Calibri"))
        {
        }

        Activity span = capture.Single();
        Assert.AreEqual("powersharp.font.resolve", span.OperationName);
        Assert.AreEqual("Calibri", span.GetTagItem("powersharp.font.family"));
    }

    [TestMethod]
    public void StartDecryption_CapturesFormat()
    {
        using var capture = new SpanCapture();

        using (PowerSharpTelemetry.StartDecryption("pptx"))
        {
        }

        Activity span = capture.Single();
        Assert.AreEqual("powersharp.decrypt", span.OperationName);
        Assert.AreEqual("pptx", span.GetTagItem("powersharp.format"));
    }

    [TestMethod]
    public void RecordFailure_OnSpan_SetsErrorStatusWithTheTypeButNotTheMessage()
    {
        using var capture = new SpanCapture();

        using (Activity? activity = PowerSharpTelemetry.StartLoad("pptx"))
        {
            PowerSharpTelemetry.RecordFailure(activity, new InvalidOperationException("secret document text"));
        }

        Activity span = capture.Single();
        Assert.AreEqual(ActivityStatusCode.Error, span.Status);
        Assert.AreEqual("InvalidOperationException", span.StatusDescription);
        Assert.AreEqual("System.InvalidOperationException", span.GetTagItem("error.type"));
        Assert.IsFalse(span.TagObjects.Any(tag => tag.Value?.ToString()?.Contains("secret", StringComparison.Ordinal) == true));
    }

    [TestMethod]
    public void RecordFailure_NullExceptionOrNullSpan_NullExceptionThrowsAndNullSpanIsIgnored()
    {
        PowerSharpTelemetry.RecordFailure(null, new InvalidOperationException());

        Assert.Throws<ArgumentNullException>(() => PowerSharpTelemetry.RecordFailure(null, null!));
    }

    [TestMethod]
    public void Spans_ListenerForAnotherSource_GetsNothing()
    {
        var spans = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "SomethingElse",
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = spans.Add,
        };
        ActivitySource.AddActivityListener(listener);

        using (Activity? activity = PowerSharpTelemetry.StartLoad("pptx"))
        {
            Assert.IsNull(activity);
        }

        Assert.IsEmpty(spans);
    }

    // ---- Instruments ----

    [TestMethod]
    public void Counters_WithListener_CaptureValuesAndTags()
    {
        using var capture = new MeasurementCapture();

        PowerSharpTelemetry.AddBytesRead(100, "pptx");
        PowerSharpTelemetry.AddBytesRead(23);
        PowerSharpTelemetry.AddBytesWritten(7, "pdf");
        PowerSharpTelemetry.AddPagesRendered(2, "managed");
        PowerSharpTelemetry.AddPagesRendered(1);
        PowerSharpTelemetry.AddCacheHits("glyph", 5);
        PowerSharpTelemetry.AddCacheMisses("glyph");
        PowerSharpTelemetry.AddBlobSpills();
        PowerSharpTelemetry.AddNativeFallbacks("native", "library-missing");

        Assert.AreEqual(100L, capture.Sum("powersharp.io.bytes_read", "powersharp.format", "pptx"));
        Assert.AreEqual(123L, capture.Sum("powersharp.io.bytes_read"));
        Assert.AreEqual(7L, capture.Sum("powersharp.io.bytes_written", "powersharp.format", "pdf"));
        Assert.AreEqual(2L, capture.Sum("powersharp.render.pages", "powersharp.render.backend", "managed"));
        Assert.AreEqual(3L, capture.Sum("powersharp.render.pages"));
        Assert.AreEqual(5L, capture.Sum("powersharp.cache.hits", "powersharp.cache.name", "glyph"));
        Assert.AreEqual(1L, capture.Sum("powersharp.cache.misses", "powersharp.cache.name", "glyph"));
        Assert.AreEqual(1L, capture.Sum("powersharp.blobs.spills"));
        Assert.AreEqual(1L, capture.Sum("powersharp.render.native_fallbacks", "powersharp.render.requested_kind", "native"));
        Assert.AreEqual(1L, capture.Sum("powersharp.render.native_fallbacks", "powersharp.render.fallback_reason", "library-missing"));
    }

    [TestMethod]
    public void Counters_ZeroOrNegativeAmounts_AreIgnored()
    {
        using var capture = new MeasurementCapture();

        PowerSharpTelemetry.AddBytesRead(0);
        PowerSharpTelemetry.AddBytesWritten(-5);
        PowerSharpTelemetry.AddPagesRendered(0);
        PowerSharpTelemetry.AddCacheHits("glyph", 0);
        PowerSharpTelemetry.AddCacheMisses("glyph", -1);
        PowerSharpTelemetry.AddBlobSpills(0);
        PowerSharpTelemetry.AddNativeFallbacks("native", "x", 0);

        Assert.AreEqual(0, capture.LongCount);
    }

    [TestMethod]
    public void Instruments_AllEight_ArePublishedWithUnits()
    {
        using var capture = new MeasurementCapture();

        var published = capture.Published.ToDictionary(instrument => instrument.Name, instrument => instrument.Unit, StringComparer.Ordinal);

        Assert.AreEqual("By", published["powersharp.io.bytes_read"]);
        Assert.AreEqual("By", published["powersharp.io.bytes_written"]);
        Assert.AreEqual("{page}", published["powersharp.render.pages"]);
        Assert.AreEqual("{hit}", published["powersharp.cache.hits"]);
        Assert.AreEqual("{miss}", published["powersharp.cache.misses"]);
        Assert.AreEqual("{spill}", published["powersharp.blobs.spills"]);
        Assert.AreEqual("{fallback}", published["powersharp.render.native_fallbacks"]);
        Assert.AreEqual("s", published["powersharp.operation.duration"]);
    }

    [TestMethod]
    public void OperationDuration_WithListener_RecordsNonNegativeSecondsTaggedWithOperationAndFormat()
    {
        using var capture = new MeasurementCapture();

        long timer = PowerSharpTelemetry.StartOperationTimer();
        PowerSharpTelemetry.RecordOperationDuration(PowerSharpTelemetry.SpanNames.Load, timer, "pptx");
        PowerSharpTelemetry.RecordOperationDuration(PowerSharpTelemetry.SpanNames.Save, PowerSharpTelemetry.StartOperationTimer());

        Assert.AreNotEqual(0L, timer);
        Assert.AreEqual(2, capture.Durations.Length);
        Assert.IsTrue(capture.Durations.All(measurement => measurement.Value >= 0));
        Assert.AreEqual("powersharp.load", capture.Durations[0].Tag("powersharp.operation"));
        Assert.AreEqual("pptx", capture.Durations[0].Tag("powersharp.format"));
        Assert.AreEqual("powersharp.save", capture.Durations[1].Tag("powersharp.operation"));
        Assert.IsNull(capture.Durations[1].Tag("powersharp.format"));
    }

    [TestMethod]
    public void OperationDuration_ZeroTimer_RecordsNothing()
    {
        using var capture = new MeasurementCapture();

        PowerSharpTelemetry.RecordOperationDuration(PowerSharpTelemetry.SpanNames.Load, 0);

        Assert.IsEmpty(capture.Durations);
    }

    // ---- No listener ----

    [TestMethod]
    public void NoListener_Helpers_ReturnNullAndAllocateNothing()
    {
        // Warm up so that JIT and static initialization are not measured.
        Exercise();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Exercise();
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
        Assert.IsNull(PowerSharpTelemetry.StartLoad("pptx"));
        Assert.IsNull(PowerSharpTelemetry.StartSave());
        Assert.IsNull(PowerSharpTelemetry.StartRenderPage(1, "native"));
        Assert.IsNull(PowerSharpTelemetry.StartExportPage("pdf", 1));
        Assert.IsNull(PowerSharpTelemetry.StartFontResolution("Calibri"));
        Assert.IsNull(PowerSharpTelemetry.StartDecryption("pptx"));
        Assert.AreEqual(0L, PowerSharpTelemetry.StartOperationTimer());
        Assert.IsFalse(PowerSharpTelemetry.ActivitySource.HasListeners());

        static void Exercise()
        {
            using (Activity? activity = PowerSharpTelemetry.StartLoad("pptx"))
            {
                PowerSharpTelemetry.SetPageCount(activity, 3);
                PowerSharpTelemetry.SetBackend(activity, "managed");
            }

            PowerSharpTelemetry.AddBytesRead(100, "pptx");
            PowerSharpTelemetry.AddBytesWritten(100, "pdf");
            PowerSharpTelemetry.AddPagesRendered(1, "managed");
            PowerSharpTelemetry.AddCacheHits("glyph");
            PowerSharpTelemetry.AddCacheMisses("glyph");
            PowerSharpTelemetry.AddBlobSpills();
            PowerSharpTelemetry.AddNativeFallbacks("native", "x");
            PowerSharpTelemetry.RecordOperationDuration(PowerSharpTelemetry.SpanNames.Load, PowerSharpTelemetry.StartOperationTimer(), "pptx");
        }
    }

    [TestMethod]
    public void Names_Constants_AreStableAndPrefixed()
    {
        Assert.AreEqual("powersharp.load", PowerSharpTelemetry.SpanNames.Load);
        Assert.AreEqual("powersharp.save", PowerSharpTelemetry.SpanNames.Save);
        Assert.AreEqual("powersharp.render.page", PowerSharpTelemetry.SpanNames.RenderPage);
        Assert.AreEqual("powersharp.export.page", PowerSharpTelemetry.SpanNames.ExportPage);
        Assert.AreEqual("powersharp.font.resolve", PowerSharpTelemetry.SpanNames.FontResolution);
        Assert.AreEqual("powersharp.decrypt", PowerSharpTelemetry.SpanNames.Decryption);
        Assert.AreEqual("powersharp.format", PowerSharpTelemetry.TagNames.Format);
        Assert.AreEqual("powersharp.page_count", PowerSharpTelemetry.TagNames.PageCount);
        Assert.AreEqual("powersharp.render.backend", PowerSharpTelemetry.TagNames.Backend);
    }

    private sealed class SpanCapture : IDisposable
    {
        private readonly List<Activity> _stopped = [];
        private readonly ActivityListener _listener;

        public SpanCapture()
        {
            _listener = new ActivityListener
            {
                ShouldListenTo = static source => source.Name == "PowerSharp",
                Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = activity =>
                {
                    lock (_stopped)
                    {
                        _stopped.Add(activity);
                    }
                },
            };
            ActivitySource.AddActivityListener(_listener);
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

    private sealed class MeasurementCapture : IDisposable
    {
        private readonly MeterListener _listener = new();
        private readonly List<Measurement> _longs = [];
        private readonly List<Measurement> _durations = [];
        private readonly List<Instrument> _published = [];

        public MeasurementCapture()
        {
            _ = PowerSharpTelemetry.Meter;
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == "PowerSharp")
                {
                    _published.Add(instrument);
                    listener.EnableMeasurementEvents(instrument);
                }
            };
            _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
            {
                lock (_longs)
                {
                    _longs.Add(new Measurement(instrument.Name, value, tags.ToArray()));
                }
            });
            _listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
            {
                lock (_durations)
                {
                    _durations.Add(new Measurement(instrument.Name, value, tags.ToArray()));
                }
            });
            _listener.Start();
        }

        public IReadOnlyList<Instrument> Published => _published;

        public int LongCount
        {
            get
            {
                lock (_longs)
                {
                    return _longs.Count;
                }
            }
        }

        public Measurement[] Durations
        {
            get
            {
                lock (_durations)
                {
                    return _durations.ToArray();
                }
            }
        }

        public long Sum(string instrument, string? tagKey = null, string? tagValue = null)
        {
            lock (_longs)
            {
                return _longs
                    .Where(measurement => measurement.Instrument == instrument && (tagKey is null || Equals(measurement.Tag(tagKey), tagValue)))
                    .Sum(measurement => (long)measurement.Value);
            }
        }

        public void Dispose()
        {
            _listener.Dispose();
        }
    }

    private readonly record struct Measurement(string Instrument, double Value, KeyValuePair<string, object?>[] Tags)
    {
        public object? Tag(string key)
        {
            foreach (KeyValuePair<string, object?> pair in Tags)
            {
                if (pair.Key == key)
                {
                    return pair.Value;
                }
            }

            return null;
        }
    }
}
