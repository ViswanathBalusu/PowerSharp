// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Reflection;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The shared <see cref="System.Diagnostics.ActivitySource"/> and <see cref="System.Diagnostics.Metrics.Meter"/>
/// of PowerSharp, both named <c>PowerSharp</c>, with helpers for the spans and instruments of spec 01 section 11.
/// </summary>
/// <remarks>
/// <para>
/// Hosts subscribe by name: <c>AddSource("PowerSharp")</c> and <c>AddMeter("PowerSharp")</c> in OpenTelemetry, or an
/// <see cref="ActivityListener"/> / <see cref="MeterListener"/> in tests. The library has no dependency on a logging
/// or telemetry framework.
/// </para>
/// <para>
/// Nothing is recorded, allocated or formatted when no listener is attached: the <c>Start*</c> helpers return
/// <see langword="null"/>, and the counter and histogram helpers return before they build any tags. Names and tag
/// keys are stable public contract and use the <c>powersharp.</c> prefix with lower-case dotted segments.
/// </para>
/// <para>
/// Spans end when the returned <see cref="Activity"/> is disposed; use <c>using</c> (a <see langword="null"/>
/// activity is fine). Call <see cref="RecordFailure"/> before a span ends because of an exception.
/// </para>
/// </remarks>
public static class PowerSharpTelemetry
{
    /// <summary>The name of the <see cref="ActivitySource"/> and of the <see cref="Meter"/>: <c>PowerSharp</c>.</summary>
    public const string SourceName = "PowerSharp";

    // The informational version of this assembly (FR-CMP-006, FR-CMP-007). It labels the ActivitySource and the Meter,
    // so hosts that subscribe by name can report which PowerSharp they run. It is read from the metadata, not stored
    // as a constant, so it cannot go stale.
    private static readonly string? s_version = typeof(PowerSharpTelemetry).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

    private static readonly Counter<long> s_bytesReadCounter;
    private static readonly Counter<long> s_bytesWrittenCounter;
    private static readonly Counter<long> s_pagesRenderedCounter;
    private static readonly Counter<long> s_cacheHitCounter;
    private static readonly Counter<long> s_cacheMissCounter;
    private static readonly Counter<long> s_blobSpillCounter;
    private static readonly Counter<long> s_nativeFallbackCounter;
    private static readonly Histogram<double> s_operationDurationHistogram;

    static PowerSharpTelemetry()
    {
        ActivitySource = new ActivitySource(SourceName, s_version);
        Meter = new Meter(SourceName, s_version);

        s_bytesReadCounter = Meter.CreateCounter<long>(InstrumentNames.BytesRead, unit: "By", description: "Bytes read from sources, packages and streams.");
        s_bytesWrittenCounter = Meter.CreateCounter<long>(InstrumentNames.BytesWritten, unit: "By", description: "Bytes written to destinations and streams.");
        s_pagesRenderedCounter = Meter.CreateCounter<long>(InstrumentNames.PagesRendered, unit: "{page}", description: "Pages rendered by a rendering backend.");
        s_cacheHitCounter = Meter.CreateCounter<long>(InstrumentNames.CacheHits, unit: "{hit}", description: "Cache lookups that found an entry, tagged with the cache name (for example the glyph cache).");
        s_cacheMissCounter = Meter.CreateCounter<long>(InstrumentNames.CacheMisses, unit: "{miss}", description: "Cache lookups that found no entry, tagged with the cache name.");
        s_blobSpillCounter = Meter.CreateCounter<long>(InstrumentNames.BlobSpills, unit: "{spill}", description: "Blobs moved from memory to a temporary file because the in-memory budget was reached.");
        s_nativeFallbackCounter = Meter.CreateCounter<long>(InstrumentNames.NativeFallbacks, unit: "{fallback}", description: "Renders that used the managed backend although the native backend was requested or preferred.");
        s_operationDurationHistogram = Meter.CreateHistogram<double>(InstrumentNames.OperationDuration, unit: "s", description: "Duration of load, save, render-page, export-page, font-resolution and decryption operations.");
    }

    /// <summary>Gets the shared activity source. Libraries of the PowerSharp family start their spans from it.</summary>
    public static ActivitySource ActivitySource { get; }

    /// <summary>Gets the shared meter. Libraries of the PowerSharp family create their instruments on it.</summary>
    public static Meter Meter { get; }

    /// <summary>Names of the spans (activity operation names).</summary>
    public static class SpanNames
    {
        /// <summary>Loading a presentation.</summary>
        public const string Load = "powersharp.load";

        /// <summary>Saving a presentation.</summary>
        public const string Save = "powersharp.save";

        /// <summary>Rendering one page.</summary>
        public const string RenderPage = "powersharp.render.page";

        /// <summary>Exporting one page.</summary>
        public const string ExportPage = "powersharp.export.page";

        /// <summary>Resolving a font request to a face.</summary>
        public const string FontResolution = "powersharp.font.resolve";

        /// <summary>Decrypting an encrypted document.</summary>
        public const string Decryption = "powersharp.decrypt";
    }

    /// <summary>Keys of the span and metric tags.</summary>
    public static class TagNames
    {
        /// <summary>The document or export format as a lower-case token such as <c>pptx</c>, <c>odp</c> or <c>pdf</c>.</summary>
        public const string Format = "powersharp.format";

        /// <summary>The number of pages of the document or of the export.</summary>
        public const string PageCount = "powersharp.page_count";

        /// <summary>The zero-based index of the page that is rendered or exported.</summary>
        public const string PageIndex = "powersharp.page_index";

        /// <summary>The rendering backend, <c>managed</c> or <c>native</c>.</summary>
        public const string Backend = "powersharp.render.backend";

        /// <summary>The kind of backend that was requested when a fallback happened (for example <c>native</c> or <c>auto</c>).</summary>
        public const string RequestedKind = "powersharp.render.requested_kind";

        /// <summary>The reason of a fallback from the native backend, as a short stable token.</summary>
        public const string FallbackReason = "powersharp.render.fallback_reason";

        /// <summary>The font family that is resolved.</summary>
        public const string FontFamily = "powersharp.font.family";

        /// <summary>The name of a cache (for example <c>glyph</c>).</summary>
        public const string CacheName = "powersharp.cache.name";

        /// <summary>The span name of the operation a duration was measured for.</summary>
        public const string Operation = "powersharp.operation";
    }

    /// <summary>Names of the instruments of the shared <see cref="Meter"/>.</summary>
    public static class InstrumentNames
    {
        /// <summary>Counter of bytes read (unit <c>By</c>), optionally tagged with <see cref="TagNames.Format"/>.</summary>
        public const string BytesRead = "powersharp.io.bytes_read";

        /// <summary>Counter of bytes written (unit <c>By</c>), optionally tagged with <see cref="TagNames.Format"/>.</summary>
        public const string BytesWritten = "powersharp.io.bytes_written";

        /// <summary>Counter of rendered pages, optionally tagged with <see cref="TagNames.Backend"/>.</summary>
        public const string PagesRendered = "powersharp.render.pages";

        /// <summary>Counter of cache hits, tagged with <see cref="TagNames.CacheName"/>.</summary>
        public const string CacheHits = "powersharp.cache.hits";

        /// <summary>Counter of cache misses, tagged with <see cref="TagNames.CacheName"/>.</summary>
        public const string CacheMisses = "powersharp.cache.misses";

        /// <summary>Counter of blobs that spilled from memory to a temporary file.</summary>
        public const string BlobSpills = "powersharp.blobs.spills";

        /// <summary>Counter of native-backend fallbacks, tagged with <see cref="TagNames.RequestedKind"/> and <see cref="TagNames.FallbackReason"/>.</summary>
        public const string NativeFallbacks = "powersharp.render.native_fallbacks";

        /// <summary>Histogram of operation durations in seconds (unit <c>s</c>), tagged with <see cref="TagNames.Operation"/> and optionally <see cref="TagNames.Format"/>.</summary>
        public const string OperationDuration = "powersharp.operation.duration";
    }

    // ---- Spans ----

    /// <summary>Starts the span of a load.</summary>
    /// <param name="format">The format token (<see cref="TagNames.Format"/>) when it is known at the start, otherwise <see langword="null"/>.</param>
    /// <returns>The started activity, or <see langword="null"/> when no listener is interested.</returns>
    public static Activity? StartLoad(string? format = null)
    {
        Activity? activity = ActivitySource.StartActivity(SpanNames.Load);
        SetTag(activity, TagNames.Format, format);
        return activity;
    }

    /// <summary>Starts the span of a save.</summary>
    /// <param name="format">The format token (<see cref="TagNames.Format"/>) when it is known at the start, otherwise <see langword="null"/>.</param>
    /// <returns>The started activity, or <see langword="null"/> when no listener is interested.</returns>
    public static Activity? StartSave(string? format = null)
    {
        Activity? activity = ActivitySource.StartActivity(SpanNames.Save);
        SetTag(activity, TagNames.Format, format);
        return activity;
    }

    /// <summary>Starts the span of rendering one page.</summary>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="backend">The backend token (<c>managed</c> or <c>native</c>), or <see langword="null"/> when not yet chosen.</param>
    /// <returns>The started activity, or <see langword="null"/> when no listener is interested.</returns>
    public static Activity? StartRenderPage(int pageIndex, string? backend = null)
    {
        Activity? activity = ActivitySource.StartActivity(SpanNames.RenderPage);
        SetTag(activity, TagNames.PageIndex, pageIndex);
        SetTag(activity, TagNames.Backend, backend);
        return activity;
    }

    /// <summary>Starts the span of exporting one page.</summary>
    /// <param name="format">The export format token such as <c>pdf</c> or <c>svg</c>.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <returns>The started activity, or <see langword="null"/> when no listener is interested.</returns>
    public static Activity? StartExportPage(string? format, int pageIndex)
    {
        Activity? activity = ActivitySource.StartActivity(SpanNames.ExportPage);
        SetTag(activity, TagNames.Format, format);
        SetTag(activity, TagNames.PageIndex, pageIndex);
        return activity;
    }

    /// <summary>Starts the span of resolving a font request.</summary>
    /// <param name="family">The requested font family, or <see langword="null"/> when not known.</param>
    /// <returns>The started activity, or <see langword="null"/> when no listener is interested.</returns>
    public static Activity? StartFontResolution(string? family = null)
    {
        Activity? activity = ActivitySource.StartActivity(SpanNames.FontResolution);
        SetTag(activity, TagNames.FontFamily, family);
        return activity;
    }

    /// <summary>Starts the span of decrypting a document.</summary>
    /// <param name="format">The format token (<see cref="TagNames.Format"/>), or <see langword="null"/> when not known.</param>
    /// <returns>The started activity, or <see langword="null"/> when no listener is interested.</returns>
    public static Activity? StartDecryption(string? format = null)
    {
        Activity? activity = ActivitySource.StartActivity(SpanNames.Decryption);
        SetTag(activity, TagNames.Format, format);
        return activity;
    }

    /// <summary>Sets the <see cref="TagNames.Format"/> tag of a span whose format became known after it started.</summary>
    /// <param name="activity">The span, or <see langword="null"/> (then nothing happens).</param>
    /// <param name="format">The format token.</param>
    public static void SetFormat(Activity? activity, string? format)
    {
        SetTag(activity, TagNames.Format, format);
    }

    /// <summary>Sets the <see cref="TagNames.PageCount"/> tag of a span.</summary>
    /// <param name="activity">The span, or <see langword="null"/> (then nothing happens).</param>
    /// <param name="pageCount">The number of pages.</param>
    public static void SetPageCount(Activity? activity, int pageCount)
    {
        SetTag(activity, TagNames.PageCount, pageCount);
    }

    /// <summary>Sets the <see cref="TagNames.Backend"/> tag of a span whose backend was chosen after it started.</summary>
    /// <param name="activity">The span, or <see langword="null"/> (then nothing happens).</param>
    /// <param name="backend">The backend token, <c>managed</c> or <c>native</c>.</param>
    public static void SetBackend(Activity? activity, string? backend)
    {
        SetTag(activity, TagNames.Backend, backend);
    }

    /// <summary>
    /// Marks a span as failed with the exception type as status description. The message of the exception is
    /// not recorded because it can contain document text.
    /// </summary>
    /// <param name="activity">The span, or <see langword="null"/> (then nothing happens).</param>
    /// <param name="exception">The exception that ends the operation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
    public static void RecordFailure(Activity? activity, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (activity is not null && activity.IsAllDataRequested)
        {
            activity.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
            activity.SetTag("error.type", exception.GetType().FullName);
        }
    }

    // ---- Instruments ----

    /// <summary>Adds to the counter of bytes read.</summary>
    /// <param name="bytes">The number of bytes; zero or negative values are ignored.</param>
    /// <param name="format">The format token for the <see cref="TagNames.Format"/> tag, or <see langword="null"/> for no tag.</param>
    public static void AddBytesRead(long bytes, string? format = null)
    {
        AddWithFormat(s_bytesReadCounter, bytes, format);
    }

    /// <summary>Adds to the counter of bytes written.</summary>
    /// <param name="bytes">The number of bytes; zero or negative values are ignored.</param>
    /// <param name="format">The format token for the <see cref="TagNames.Format"/> tag, or <see langword="null"/> for no tag.</param>
    public static void AddBytesWritten(long bytes, string? format = null)
    {
        AddWithFormat(s_bytesWrittenCounter, bytes, format);
    }

    /// <summary>Adds to the counter of rendered pages.</summary>
    /// <param name="pages">The number of pages; zero or negative values are ignored.</param>
    /// <param name="backend">The backend token for the <see cref="TagNames.Backend"/> tag, or <see langword="null"/> for no tag.</param>
    public static void AddPagesRendered(long pages, string? backend = null)
    {
        if (pages <= 0 || !s_pagesRenderedCounter.Enabled)
        {
            return;
        }

        if (backend is null)
        {
            s_pagesRenderedCounter.Add(pages);
        }
        else
        {
            s_pagesRenderedCounter.Add(pages, new KeyValuePair<string, object?>(TagNames.Backend, backend));
        }
    }

    /// <summary>Adds cache hits.</summary>
    /// <param name="cacheName">The cache name for the <see cref="TagNames.CacheName"/> tag, for example <c>glyph</c>.</param>
    /// <param name="count">The number of hits; zero or negative values are ignored.</param>
    public static void AddCacheHits(string cacheName, long count = 1)
    {
        AddCache(s_cacheHitCounter, cacheName, count);
    }

    /// <summary>Adds cache misses.</summary>
    /// <param name="cacheName">The cache name for the <see cref="TagNames.CacheName"/> tag, for example <c>glyph</c>.</param>
    /// <param name="count">The number of misses; zero or negative values are ignored.</param>
    public static void AddCacheMisses(string cacheName, long count = 1)
    {
        AddCache(s_cacheMissCounter, cacheName, count);
    }

    /// <summary>Counts blobs that spilled from memory to a temporary file.</summary>
    /// <param name="count">The number of spills; zero or negative values are ignored.</param>
    public static void AddBlobSpills(long count = 1)
    {
        if (count > 0)
        {
            s_blobSpillCounter.Add(count);
        }
    }

    /// <summary>Counts a render that fell back from the native backend to the managed backend.</summary>
    /// <param name="requestedKind">The backend kind that was requested, for example <c>native</c> or <c>auto</c>.</param>
    /// <param name="reason">A short stable token for the reason of the fallback.</param>
    /// <param name="count">The number of fallbacks; zero or negative values are ignored.</param>
    public static void AddNativeFallbacks(string requestedKind, string reason, long count = 1)
    {
        if (count <= 0 || !s_nativeFallbackCounter.Enabled)
        {
            return;
        }

        s_nativeFallbackCounter.Add(
            count,
            new KeyValuePair<string, object?>(TagNames.RequestedKind, requestedKind),
            new KeyValuePair<string, object?>(TagNames.FallbackReason, reason));
    }

    /// <summary>
    /// Starts a timer for <see cref="RecordOperationDuration"/>. The timer costs nothing when no listener observes
    /// the duration histogram: it returns 0 and the later record call returns immediately.
    /// </summary>
    /// <returns>An opaque timer value to pass to <see cref="RecordOperationDuration"/>.</returns>
    public static long StartOperationTimer()
    {
        return s_operationDurationHistogram.Enabled ? Stopwatch.GetTimestamp() : 0;
    }

    /// <summary>Records the time since <see cref="StartOperationTimer"/> in the duration histogram.</summary>
    /// <param name="operation">The span name of the operation, one of the <see cref="SpanNames"/> constants.</param>
    /// <param name="timer">The value returned by <see cref="StartOperationTimer"/>. Zero is ignored.</param>
    /// <param name="format">The format token for the <see cref="TagNames.Format"/> tag, or <see langword="null"/> for no tag.</param>
    public static void RecordOperationDuration(string operation, long timer, string? format = null)
    {
        if (timer == 0 || !s_operationDurationHistogram.Enabled)
        {
            return;
        }

        double seconds = Stopwatch.GetElapsedTime(timer).TotalSeconds;
        if (format is null)
        {
            s_operationDurationHistogram.Record(seconds, new KeyValuePair<string, object?>(TagNames.Operation, operation));
        }
        else
        {
            s_operationDurationHistogram.Record(
                seconds,
                new KeyValuePair<string, object?>(TagNames.Operation, operation),
                new KeyValuePair<string, object?>(TagNames.Format, format));
        }
    }

    private static void SetTag(Activity? activity, string key, string? value)
    {
        if (value is not null && activity is not null && activity.IsAllDataRequested)
        {
            activity.SetTag(key, value);
        }
    }

    private static void SetTag(Activity? activity, string key, int value)
    {
        if (activity is not null && activity.IsAllDataRequested)
        {
            activity.SetTag(key, value);
        }
    }

    private static void AddWithFormat(Counter<long> counter, long bytes, string? format)
    {
        if (bytes <= 0 || !counter.Enabled)
        {
            return;
        }

        if (format is null)
        {
            counter.Add(bytes);
        }
        else
        {
            counter.Add(bytes, new KeyValuePair<string, object?>(TagNames.Format, format));
        }
    }

    private static void AddCache(Counter<long> counter, string cacheName, long count)
    {
        if (count <= 0 || !counter.Enabled)
        {
            return;
        }

        counter.Add(count, new KeyValuePair<string, object?>(TagNames.CacheName, cacheName));
    }
}
