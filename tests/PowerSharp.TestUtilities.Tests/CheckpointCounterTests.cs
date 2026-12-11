// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Cancellation;

namespace PowerSharp.Testing.Tests;

/// <summary>Tests of <see cref="CheckpointCounter"/> (T05.03.07, TR-DIA-007, FR-DIA-191).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DIA-007")]
public sealed class CheckpointCounterTests
{
    [TestMethod]
    public void Hit_CountingMode_OnlyCounts()
    {
        var counter = new CheckpointCounter();

        for (int i = 0; i < 7; i++)
        {
            counter.Hit();
        }

        Assert.AreEqual(7, counter.Count);
        Assert.AreEqual(0, counter.CancelAtIndex);
        Assert.IsFalse(counter.CancellationTriggered);
        Assert.IsFalse(counter.Token.CanBeCanceled);
    }

    [TestMethod]
    public void Hit_AtTheCancelIndex_CancelsAndThrowsWithTheToken()
    {
        using var source = new CancellationTokenSource();
        var counter = new CheckpointCounter(source, 3);

        counter.Hit();
        counter.Hit();
        Assert.IsFalse(counter.CancellationTriggered);

        OperationCanceledException exception = Assert.ThrowsExactly<OperationCanceledException>(counter.Hit);

        Assert.AreEqual(source.Token, exception.CancellationToken);
        Assert.IsTrue(counter.CancellationTriggered);
        Assert.IsTrue(source.IsCancellationRequested);
        Assert.AreEqual(3, counter.Count);
    }

    [TestMethod]
    public void Hit_AfterTheCancellation_KeepsThrowingAndCounting()
    {
        using var source = new CancellationTokenSource();
        var counter = new CheckpointCounter(source, 1);

        Assert.ThrowsExactly<OperationCanceledException>(counter.Hit);
        Assert.ThrowsExactly<OperationCanceledException>(counter.Hit);

        Assert.AreEqual(2, counter.Count);
    }

    [TestMethod]
    public void Hit_CancelIndexZeroWithASource_CountsWithoutCancelling()
    {
        using var source = new CancellationTokenSource();
        var counter = new CheckpointCounter(source, 0);

        counter.Hit();
        counter.Hit();

        Assert.AreEqual(2, counter.Count);
        Assert.IsFalse(source.IsCancellationRequested);
    }

    [TestMethod]
    public void Hit_FromParallelWorkers_CountsEveryHitAndCancelsOnce()
    {
        using var source = new CancellationTokenSource();
        var counter = new CheckpointCounter(source, 500);
        int thrown = 0;

        Parallel.For(0, 1000, _ =>
        {
            try
            {
                counter.Hit();
            }
            catch (OperationCanceledException)
            {
                Interlocked.Increment(ref thrown);
            }
        });

        Assert.AreEqual(1000, counter.Count);
        Assert.IsTrue(counter.CancellationTriggered);
        Assert.IsGreaterThanOrEqualTo(1, thrown);
    }

    [TestMethod]
    public void AsProgress_EveryReportIsACheckpoint()
    {
        using var source = new CancellationTokenSource();
        var counter = new CheckpointCounter(source, 2);
        IProgress<string> progress = counter.AsProgress<string>();

        progress.Report("a");

        Assert.ThrowsExactly<OperationCanceledException>(() => progress.Report("b"));
        Assert.AreEqual(2, counter.Count);
    }

    [TestMethod]
    public void Constructor_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new CheckpointCounter(null!, 1));
        using var source = new CancellationTokenSource();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CheckpointCounter(source, -1));
    }
}
