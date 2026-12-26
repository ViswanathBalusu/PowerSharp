// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>
/// A benchmark made of delegates: <c>create</c> builds the state of one worker, <c>before</c> and <c>after</c> run around each iteration without
/// being timed, and <c>run</c> is the measured operation.
/// </summary>
internal sealed class Case<TState> : IBenchmark
    where TState : class
{
    private readonly Func<TState> _create;
    private readonly Action<TState> _run;
    private readonly Action<TState>? _before;
    private readonly Action<TState>? _after;
    private readonly Func<BenchmarkDescriptor> _descriptor;
    private TState[] _workers = [];

    public Case(Func<BenchmarkDescriptor> descriptor, Func<TState> create, Action<TState> run, Action<TState>? before = null, Action<TState>? after = null)
    {
        _descriptor = descriptor;
        _create = create;
        _run = run;
        _before = before;
        _after = after;
    }

    public BenchmarkDescriptor Descriptor => _descriptor();

    /// <summary>Gets or initializes the figures that are neither the time nor the allocation.</summary>
    public Func<TState, IReadOnlyDictionary<string, double>>? Figures { get; init; }

    public void Setup(int degreeOfParallelism)
    {
        _workers = [.. Enumerable.Range(0, degreeOfParallelism).Select(_ => _create())];
    }

    public void IterationSetup(int worker)
    {
        _before?.Invoke(_workers[worker]);
    }

    public void Run(int worker)
    {
        _run(_workers[worker]);
    }

    public void IterationTeardown(int worker)
    {
        _after?.Invoke(_workers[worker]);
    }

    public IReadOnlyDictionary<string, double>? Measure()
    {
        return Figures?.Invoke(_workers[0]);
    }

    public void Teardown()
    {
        foreach (IDisposable state in _workers.OfType<IDisposable>())
        {
            state.Dispose();
        }

        _workers = [];
    }
}
