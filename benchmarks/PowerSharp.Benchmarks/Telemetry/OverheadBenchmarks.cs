// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Pptx;
using PowerSharp.CorpusGen;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Telemetry;

/// <summary>
/// T35.16.06: what the spans and instruments add to a load and to a render (NFR-NFR-270, TR-NFR-010). <c>.silent</c> has no listener and <c>.listened</c> has an
/// <see cref="ActivityListener"/> and a <see cref="MeterListener"/> that take everything. A benchmark over its budget fails.
/// </summary>
/// <remarks>
/// <para>
/// With listeners, an operation without them runs right before each measured one, and the fastest of both are compared, so that a load of the computer meets both. More
/// pairs run while the budget seems to be exceeded.
/// </para>
/// <para>
/// Without listeners there is no uninstrumented library to compare with. So the calls that an operation makes are counted once with listeners, and their number times
/// the time of a call that nobody listens to is compared with the time of the operation.
/// </para>
/// </remarks>
internal static class OverheadBenchmarks
{
    /// <summary>The part of an operation that the instrumentation may take without a listener.</summary>
    public const double SilentBudget = 0.005;

    /// <summary>The part of an operation that the instrumentation may add with listeners.</summary>
    public const double ListenedBudget = 0.03;

    // The first operations are compiled while they run, and a minimum needs a few of them.
    private const int WarmUp = 5;
    private const int Compared = 10;

    // Another program can only make a run slower. So before the benchmark says that the budget is exceeded, it runs this many more pairs, which make both minima better. It runs all of them and
    // judges once: to stop at the first pair that is within the budget would let a real overhead pass by luck.
    private const int MorePairs = 300;

    public static IEnumerable<IBenchmark> Create()
    {
        var text = Input.Built("generated:text-heavy-100", "none", LoadBenchmarks.CreateDeck);
        yield return Silent(text, "telemetry.load.silent", "load", () => new Load(text.Bytes));
        yield return Listened(text, "telemetry.load.listened", "load", () => new Load(text.Bytes));

        var slide = Input.Deck(SizeClass.XS);
        yield return Silent(slide, "telemetry.render.silent", "render", () => new Render(slide.Bytes));
        yield return Listened(slide, "telemetry.render.listened", "render", () => new Render(slide.Bytes));

        // One call for each kind of instrumentation that an operation makes.
        yield return Micro.Of("telemetry.call.silent.x1000", "diagnostics", static () => SilentCalls(Micro.Batch), "NFR-NFR-270");
    }

    private static Case<Operation> Silent(Input deck, string id, string category, Func<Operation> create)
    {
        return new Case<Operation>(
            () => deck.Describe(id, category, "NFR-NFR-270"),
            () =>
            {
                Operation operation = create();
                using var listeners = new Listeners();
                operation.Run();
                operation.Calls = listeners.Heard;
                return operation;
            },
            static operation => operation.RunTimed(ref operation.Silent),
            after: static operation => operation.CheckSilent());
    }

    private static Case<Operation> Listened(Input deck, string id, string category, Func<Operation> create)
    {
        return new Case<Operation>(
            () => deck.Describe(id, category, "NFR-NFR-270"),
            create,
            static operation => operation.RunTimed(ref operation.Listened),
            before: static operation =>
            {
                operation.RunTimed(ref operation.Silent);
                operation.Listeners = new Listeners();
            },
            after: static operation =>
            {
                long heard = operation.Listeners!.Heard;
                operation.Listeners.Dispose();
                operation.CheckListened(heard);
            });
    }

    // Half of the calls are for spans and half for counters.
    private static void SilentCalls(int count)
    {
        for (int i = 0; i < count; i += 2)
        {
            using Activity? activity = PowerSharpTelemetry.StartLoad();
            PowerSharpTelemetry.AddCacheHits("benchmark");
        }
    }

    private static double SilentCallSeconds()
    {
        double best = double.MaxValue;
        for (int i = 0; i < 100; i++)
        {
            long start = Stopwatch.GetTimestamp();
            SilentCalls(Micro.Batch);
            best = Math.Min(best, Stopwatch.GetElapsedTime(start).TotalSeconds / Micro.Batch);
        }

        return best;
    }

    /// <summary>The operation and the fastest times of it.</summary>
    private abstract class Operation : IDisposable
    {
        public Best Silent;
        public Best Listened;

        public long Calls { get; set; }

        public Listeners? Listeners { get; set; }

        public abstract void Run();

        public void RunTimed(ref Best best)
        {
            long start = Stopwatch.GetTimestamp();
            Run();
            best.Add(Stopwatch.GetElapsedTime(start).TotalSeconds);
        }

        public void CheckSilent()
        {
            if (Silent.Count == Compared)
            {
                double part = Calls * SilentCallSeconds() / Silent.Seconds;
                if (part > SilentBudget)
                {
                    for (int i = 0; i < MorePairs; i++)
                    {
                        RunTimed(ref Silent);
                    }

                    part = Calls * SilentCallSeconds() / Silent.Seconds;
                }

                Check("without a listener", part, SilentBudget);
            }
        }

        public void CheckListened(long heard)
        {
            if (heard == 0)
            {
                throw new InvalidOperationException("The listeners of the benchmark heard nothing.");
            }

            if (Listened.Count == Compared)
            {
                if ((Listened.Seconds / Silent.Seconds) - 1 > ListenedBudget)
                {
                    for (int i = 0; i < MorePairs; i++)
                    {
                        RunTimed(ref Silent);
                        using var listeners = new Listeners();
                        RunTimed(ref Listened);
                    }
                }

                Check("with listeners", (Listened.Seconds / Silent.Seconds) - 1, ListenedBudget);
            }
        }

        public virtual void Dispose()
        {
            Listeners?.Dispose();
        }

        private static void Check(string how, double part, double budget)
        {
            if (part > budget)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The telemetry adds {part:P2} {how}, and the budget is {budget:P2}."));
            }
        }
    }

    private struct Best
    {
        private int _all;

        public double Seconds { get; private set; }

        public readonly int Count => Math.Max(0, _all - WarmUp);

        public void Add(double seconds)
        {
            Seconds = ++_all <= WarmUp + 1 ? seconds : Math.Min(Seconds, seconds);
        }
    }

    private sealed class Load(byte[] deck) : Operation
    {
        public override void Run()
        {
            using var presentation = Presentation.Load(deck);
        }
    }

    private sealed class Render : Operation
    {
        private readonly Presentation _presentation;

        public Render(byte[] deck)
        {
            _presentation = Presentation.Load(deck);
        }

        public override void Run()
        {
            using RenderedImage image = _presentation.Slides[0].RenderToImage(new RasterOptions { Width = 1920, Height = 1080, Backend = RasterBackendKind.Managed });
        }

        public override void Dispose()
        {
            _presentation.Dispose();
            base.Dispose();
        }
    }

    /// <summary>Listens to everything, as an exporter does, and counts what it hears.</summary>
    private sealed class Listeners : IDisposable
    {
        private readonly ActivityListener _activities;
        private readonly MeterListener _meters;
        private long _heard;

        public Listeners()
        {
            _activities = new ActivityListener
            {
                ShouldListenTo = static source => source.Name == PowerSharpTelemetry.SourceName,
                Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = _ => Interlocked.Increment(ref _heard),
            };
            _meters = new MeterListener
            {
                InstrumentPublished = static (instrument, listener) =>
                {
                    if (instrument.Meter.Name == PowerSharpTelemetry.SourceName)
                    {
                        listener.EnableMeasurementEvents(instrument);
                    }
                },
            };
            _meters.SetMeasurementEventCallback<long>((_, _, _, _) => Interlocked.Increment(ref _heard));
            _meters.SetMeasurementEventCallback<double>((_, _, _, _) => Interlocked.Increment(ref _heard));
            ActivitySource.AddActivityListener(_activities);
            _meters.Start();
        }

        public long Heard => Interlocked.Read(ref _heard);

        public void Dispose()
        {
            _activities.Dispose();
            _meters.Dispose();
        }
    }
}
