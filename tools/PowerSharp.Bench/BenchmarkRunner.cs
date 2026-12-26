// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.ExceptionServices;

namespace PowerSharp.Bench;

/// <summary>The rules of spec 35 section 3.4 and docs/perf/methodology.md.</summary>
public sealed record RunnerOptions
{
    /// <summary>One iteration repeats the operation until this much measured time has passed, at least once.</summary>
    public TimeSpan IterationTime { get; init; } = TimeSpan.FromMilliseconds(100);

    /// <summary>Warm-up does not end before this much measured time, unless <see cref="MaxWarmupIterations"/> is reached first.</summary>
    public TimeSpan MinWarmupTime { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Warm-up ends after this much measured time even when the times still vary. Only quick mode sets it.</summary>
    public TimeSpan MaxWarmupTime { get; init; } = TimeSpan.MaxValue;

    /// <summary>The most warm-up iterations.</summary>
    public int MaxWarmupIterations { get; init; } = 50;

    /// <summary>Warm-up ends when the coefficient of variation of the last five iterations is at most this.</summary>
    public double WarmupVariation { get; init; } = 0.02;

    /// <summary>The least measured iterations.</summary>
    public int MinIterations { get; init; } = 15;

    /// <summary>The least total measured time.</summary>
    public TimeSpan MinMeasureTime { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>The number of workers that run the operation at the same time.</summary>
    public int DegreeOfParallelism { get; init; } = 1;

    /// <summary>The clock; tests pass one that the workload advances.</summary>
    public TimeProvider Clock { get; init; } = TimeProvider.System;
}

/// <summary>Warms up and measures one benchmark (FR-NFR-002, FR-NFR-021).</summary>
public sealed class BenchmarkRunner : IBenchmarkRunner
{
    private const int WarmupWindow = 5;

    private readonly RunnerOptions _options;
    private readonly Func<EnvironmentProbeResult> _environment;

    public BenchmarkRunner(RunnerOptions? options = null, Func<EnvironmentProbeResult>? environment = null)
    {
        _options = options ?? new RunnerOptions();
        ArgumentOutOfRangeException.ThrowIfLessThan(_options.DegreeOfParallelism, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(_options.MinIterations, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(_options.MaxWarmupIterations);
        _environment = environment ?? EnvironmentProbe.Capture;
    }

    /// <inheritdoc/>
    public BenchmarkResult Run(IBenchmark benchmark)
    {
        ArgumentNullException.ThrowIfNull(benchmark);
        int degree = _options.DegreeOfParallelism;
        benchmark.Setup(degree);
        try
        {
            // Read after the setup, so that the hash of a generated input is that of the bytes measured (FR-NFR-052).
            BenchmarkDescriptor descriptor = benchmark.Descriptor;
            using Workers workers = new(benchmark, degree, _options.Clock);
            (int warmups, string warmupEnd) = WarmUp(workers);

            MemoryProbe memory = new(parallel: degree > 1);
            workers.Probe = memory;
            memory.Begin();
            List<double> samples = [];
            TimeSpan measured = TimeSpan.Zero;
            while (samples.Count < _options.MinIterations || measured < _options.MinMeasureTime)
            {
                (double perRound, TimeSpan total) = Iterate(workers);
                samples.Add(perRound);
                measured += total;
            }

            MemoryReading reading = memory.End();
            IReadOnlyDictionary<string, double>? measurements = benchmark.Measure();
            EnvironmentProbeResult environment = _environment();
            return new BenchmarkResult(
                descriptor.Id,
                descriptor.Budgets,
                descriptor.Category,
                descriptor.SizeClass,
                descriptor.InputId,
                descriptor.InputSha256,
                environment.Environment,
                Statistics.Median(samples),
                Statistics.Percentile(samples, 0.95),
                samples.Min(),
                samples.Count,
                reading.AllocatedBytesPerOp,
                reading.PeakManagedBytes,
                reading.PeakWorkingSetBytes,
                reading.Gen0,
                reading.Gen1,
                reading.Gen2,
                descriptor.Backend,
                environment.CommitSha,
                _options.Clock.GetUtcNow())
            {
                SampleMs = samples,
                WarmupIterations = warmups,
                WarmupEnd = warmupEnd,
                DegreeOfParallelism = degree,
                Measurements = measurements,
            };
        }
        finally
        {
            benchmark.Teardown();
        }
    }

    private (int Iterations, string End) WarmUp(Workers workers)
    {
        Queue<double> last = new();
        TimeSpan spent = TimeSpan.Zero;
        for (int i = 1; i <= _options.MaxWarmupIterations; i++)
        {
            (double perRound, TimeSpan total) = Iterate(workers);
            spent += total;
            last.Enqueue(perRound);
            if (last.Count > WarmupWindow)
            {
                last.Dequeue();
            }

            if (last.Count == WarmupWindow && spent >= _options.MinWarmupTime && Statistics.CoefficientOfVariation(last) <= _options.WarmupVariation)
            {
                return (i, "stable");
            }

            if (last.Count == WarmupWindow && spent >= _options.MaxWarmupTime)
            {
                return (i, "max-time");
            }
        }

        return (_options.MaxWarmupIterations, "max-iterations");
    }

    private (double PerRoundMs, TimeSpan Total) Iterate(Workers workers)
    {
        TimeSpan total = TimeSpan.Zero;
        int rounds = 0;
        do
        {
            total += workers.Round();
            rounds++;
        }
        while (total < _options.IterationTime);

        return (total.TotalMilliseconds / rounds, total);
    }

    /// <summary>Runs rounds: one operation on each worker, timed from the release of the workers to the end of the last one.</summary>
    private sealed class Workers : IDisposable
    {
        private readonly IBenchmark _benchmark;
        private readonly TimeProvider _clock;
        private readonly Thread[] _threads;
        private readonly Barrier? _start;
        private readonly Barrier? _end;
        private volatile bool _stop;
        private Exception? _failure;

        public Workers(IBenchmark benchmark, int degree, TimeProvider clock)
        {
            _benchmark = benchmark;
            _clock = clock;
            if (degree == 1)
            {
                _threads = [];
                return;
            }

            _start = new Barrier(degree + 1);
            _end = new Barrier(degree + 1);
            _threads = new Thread[degree];
            for (int i = 0; i < degree; i++)
            {
                int worker = i;
                _threads[i] = new Thread(() => Loop(worker)) { IsBackground = true, Name = "bench-worker" };
                _threads[i].Start();
            }
        }

        public MemoryProbe? Probe { get; set; }

        public TimeSpan Round()
        {
            int degree = Math.Max(1, _threads.Length);
            for (int i = 0; i < degree; i++)
            {
                _benchmark.IterationSetup(i);
            }

            Probe?.BeforeOperation();
            long start = _clock.GetTimestamp();
            if (_start is null)
            {
                _benchmark.Run(0);
            }
            else
            {
                _start.SignalAndWait();
                _end!.SignalAndWait();
            }

            TimeSpan elapsed = _clock.GetElapsedTime(start);
            Probe?.AfterOperation(degree);
            if (_failure is not null)
            {
                ExceptionDispatchInfo.Throw(_failure);
            }

            for (int i = 0; i < degree; i++)
            {
                _benchmark.IterationTeardown(i);
            }

            return elapsed;
        }

        public void Dispose()
        {
            if (_start is null)
            {
                return;
            }

            _stop = true;
            _start.SignalAndWait();
            foreach (Thread thread in _threads)
            {
                thread.Join();
            }

            _start.Dispose();
            _end!.Dispose();
        }

        private void Loop(int worker)
        {
            while (true)
            {
                _start!.SignalAndWait();
                if (_stop)
                {
                    return;
                }

                try
                {
                    _benchmark.Run(worker);
                }
                catch (Exception exception)
                {
                    _failure = exception;
                }

                _end!.SignalAndWait();
            }
        }
    }
}
