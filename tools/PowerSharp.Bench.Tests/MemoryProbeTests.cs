// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench.Tests;

[TestClass]
[DoNotParallelize]
public sealed class MemoryProbeTests
{
    private const int Size = 1_000_000;

    [TestMethod]
    public void SingleThread_CountsWhatTheOperationAllocates()
    {
        MemoryProbe probe = new(parallel: false);
        probe.Begin();
        List<byte[]> kept = new(4);
        for (int i = 0; i < 4; i++)
        {
            probe.BeforeOperation();
            kept.Add(new byte[Size]);
            probe.AfterOperation(1);
        }

        MemoryReading reading = probe.End();

        Assert.IsGreaterThanOrEqualTo(Size, reading.AllocatedBytesPerOp);
        Assert.IsLessThan(Size + 1000, reading.AllocatedBytesPerOp);
        Assert.IsGreaterThanOrEqualTo(4L * Size, reading.PeakManagedBytes);
        Assert.IsGreaterThan(reading.PeakManagedBytes / 2, reading.PeakWorkingSetBytes);
        GC.KeepAlive(kept);
    }

    [TestMethod]
    public void Parallel_CountsAllocationsOfOtherThreads()
    {
        MemoryProbe probe = new(parallel: true);
        probe.Begin();
        byte[]? kept = null;
        probe.BeforeOperation();
        Thread thread = new(() => kept = new byte[Size]);
        thread.Start();
        thread.Join();
        probe.AfterOperation(1);

        Assert.IsGreaterThanOrEqualTo(Size, probe.End().AllocatedBytesPerOp);
        GC.KeepAlive(kept);
    }

    [TestMethod]
    public void CountsCollections()
    {
        MemoryProbe probe = new(parallel: false);
        probe.Begin();
        GC.Collect();

        Assert.IsGreaterThanOrEqualTo(1, probe.End().Gen2);
    }
}
