// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;

namespace PowerSharp.Bench;

/// <summary>What <see cref="MemoryProbe"/> read over the measured iterations.</summary>
public readonly record struct MemoryReading(
    long AllocatedBytesPerOp,
    long PeakManagedBytes,
    long PeakWorkingSetBytes,
    int Gen0,
    int Gen1,
    int Gen2);

/// <summary>
/// Allocation per operation and peak memory (FR-NFR-004, FR-NFR-005). Allocation is counted only between
/// <see cref="BeforeOperation"/> and <see cref="AfterOperation"/>: per thread for a single-threaded run, process-wide and precise for a
/// parallel one. The managed peak is the largest heap size that <see cref="GC.GetGCMemoryInfo()"/> reported after an operation or at the end;
/// the working set peak is that of the whole process, so a result is clean only when the process ran one benchmark.
/// </summary>
public sealed class MemoryProbe
{
    private readonly bool _parallel;
    private long _before;
    private long _allocated;
    private long _operations;
    private long _peakManaged;
    private long _peakWorkingSet;
    private int _gen0;
    private int _gen1;
    private int _gen2;

    public MemoryProbe(bool parallel)
    {
        _parallel = parallel;
    }

    /// <summary>Starts a measurement; the heap is collected first, so that earlier garbage is not in the peak.</summary>
    public void Begin()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        _allocated = 0;
        _operations = 0;
        _peakManaged = 0;
        _peakWorkingSet = 0;
        _gen0 = GC.CollectionCount(0);
        _gen1 = GC.CollectionCount(1);
        _gen2 = GC.CollectionCount(2);
        Sample();
    }

    public void BeforeOperation()
    {
        _before = Allocated();
    }

    /// <summary>Ends the count of one round of <paramref name="operations"/> operations.</summary>
    public void AfterOperation(int operations)
    {
        _allocated += Allocated() - _before;
        _operations += operations;
        Sample();
    }

    /// <summary>Ends the measurement. One collection is forced so that the heap size is current; it is not in the GC counts.</summary>
    public MemoryReading End()
    {
        int gen0 = GC.CollectionCount(0) - _gen0;
        int gen1 = GC.CollectionCount(1) - _gen1;
        int gen2 = GC.CollectionCount(2) - _gen2;
        GC.Collect();
        Sample();
        using (var process = Process.GetCurrentProcess())
        {
            _peakWorkingSet = Math.Max(_peakWorkingSet, process.PeakWorkingSet64);
        }

        long perOperation = _operations == 0 ? 0 : _allocated / _operations;
        return new MemoryReading(perOperation, _peakManaged, _peakWorkingSet, gen0, gen1, gen2);
    }

    private long Allocated()
    {
        return _parallel ? GC.GetTotalAllocatedBytes(precise: true) : GC.GetAllocatedBytesForCurrentThread();
    }

    private void Sample()
    {
        _peakManaged = Math.Max(_peakManaged, GC.GetGCMemoryInfo().HeapSizeBytes);

        // Process.PeakWorkingSet64 is not implemented on every system, so the current value is sampled too.
        _peakWorkingSet = Math.Max(_peakWorkingSet, Environment.WorkingSet);
    }
}
