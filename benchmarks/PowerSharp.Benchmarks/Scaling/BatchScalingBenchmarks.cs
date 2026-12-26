// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Globalization;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Export.Pdf;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Benchmarks.Scaling;

/// <summary>
/// T35.08.01: how the throughput grows with the workers, at 1, 2, 4 and 8 of them and with server GC (NFR-NFR-120 to 123). <c>scaling.decks.wN</c> converts one M deck to PDF on each of N
/// workers, so N decks in an operation; <c>scaling.slides.wN</c> renders the slides of one M deck with a degree of parallelism of N. The speedup of N workers is <c>itemsPerSecond</c> divided by
/// that of one worker.
/// </summary>
internal static class BatchScalingBenchmarks
{
    private static readonly int[] s_workers = [1, 2, 4, 8];

    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Deck(SizeClass.M);
        foreach (int workers in s_workers)
        {
            yield return new Scaling(deck, workers, "decks", ["NFR-NFR-120", "NFR-NFR-122", "NFR-NFR-123"], () => ConvertDecks(deck.Bytes, workers));
            yield return new Scaling(deck, workers, "slides", ["NFR-NFR-121", "NFR-NFR-122", "NFR-NFR-123"], () => RenderSlides(deck.Bytes, workers));
        }
    }

    // A worker does all that a batch does for a deck: it loads it, converts it on its own thread and closes it.
    private static int ConvertDecks(byte[] deck, int workers)
    {
        var options = new PdfExportOptions();
        options = options with
        {
            Metadata = options.Metadata with { Title = "Benchmark", Language = "en-US" },
            Runtime = options.Runtime with { MaxDegreeOfParallelism = 1 },
        };

        // Threads of their own and not of the pool, which starts more of them only after a while.
        Run(workers, () =>
        {
            using var presentation = Presentation.Load(deck);
            _ = presentation.SaveAsPdf(Stream.Null, options);
        });
        return workers;
    }

    // Pages are encoded one after the other, so the format is the one that costs next to nothing.
    private static int RenderSlides(byte[] deck, int workers)
    {
        using var presentation = Presentation.Load(deck);
        presentation.SaveAsImages(static _ => Stream.Null, new RasterOptions { Width = 1920, Height = 1080, Format = RasterFormat.Bmp }, new RenderOptions { MaxDegreeOfParallelism = workers });
        return presentation.Slides.Count;
    }

    private static void Run(int workers, Action work)
    {
        var failures = new Exception?[workers];
        Thread[] threads =
        [
            .. Enumerable.Range(0, workers).Select(index => new Thread(() =>
            {
                try
                {
                    work();
                }
                catch (Exception exception)
                {
                    failures[index] = exception;
                }
            }) { IsBackground = true, Name = "bench-worker" }),
        ];
        foreach (Thread thread in threads)
        {
            thread.Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        if (failures.OfType<Exception>().ToArray() is { Length: > 0 } thrown)
        {
            throw new AggregateException(thrown);
        }
    }

    private sealed class Scaling(Input deck, int workers, string kind, string[] budgets, Func<int> run) : IBenchmark, IDisposable
    {
        private readonly List<double> _rates = [];
        private ContentionListener? _contention;
        private TimeSpan _processor;

        public BenchmarkDescriptor Descriptor => deck.Describe(string.Create(CultureInfo.InvariantCulture, $"scaling.{kind}.w{workers}"), "scaling", budgets) with { ServerGc = true, Tags = ["scaling"] };

        public void Setup(int degreeOfParallelism)
        {
            _ = deck.Bytes;
            _rates.Clear();
            _processor = TimeSpan.Zero;
            _contention = new ContentionListener();
        }

        public void Run(int worker)
        {
            TimeSpan before = Environment.CpuUsage.TotalTime;
            long start = Stopwatch.GetTimestamp();
            int items = run();
            _rates.Add(items / Stopwatch.GetElapsedTime(start).TotalSeconds);
            _processor += Environment.CpuUsage.TotalTime - before;
        }

        public IReadOnlyDictionary<string, double> Measure()
        {
            // Every deck is closed: what is left beside the bytes of the input are the caches that all decks of the process share.
            long shared = RetainedMemory.Read() - deck.Bytes.LongLength;
            double waited = _contention!.Waited.TotalMilliseconds;
            _rates.Sort();
            return new Dictionary<string, double>(StringComparer.Ordinal)
            {
                ["itemsPerSecond"] = _rates[_rates.Count / 2],
                ["contentionMs"] = waited,
                ["contentionShareOfCpuPercent"] = 100 * waited / _processor.TotalMilliseconds,
                ["sharedCachesBytes"] = shared,
            };
        }

        public void Teardown()
        {
            Dispose();
        }

        public void Dispose()
        {
            _contention?.Dispose();
            _contention = null;
        }
    }

    /// <summary>Adds up how long threads waited for locks that others held: the events of the runtime, from the warm-up on.</summary>
    private sealed class ContentionListener : EventListener
    {
        private const EventKeywords Contention = (EventKeywords)0x4000;
        private const int ContentionStop = 91;

        private long _nanoseconds;

        public TimeSpan Waited => TimeSpan.FromMicroseconds(Interlocked.Read(ref _nanoseconds) / 1000.0);

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name == "Microsoft-Windows-DotNETRuntime")
            {
                EnableEvents(eventSource, EventLevel.Informational, Contention);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            // ContentionStop_V1: flags, the instance of the runtime, the duration in nanoseconds.
            if (eventData.EventId == ContentionStop && eventData.Payload is [_, _, double duration])
            {
                _ = Interlocked.Add(ref _nanoseconds, (long)duration);
            }
        }
    }
}
