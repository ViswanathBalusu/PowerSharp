// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.IO;
using PowerSharp.Testing.Cancellation;

namespace PowerSharp.Testing.Tests;

/// <summary>
/// Tests of <see cref="CancellationSweep"/> (T05.03.07, TR-DIA-007, FR-DIA-191, FR-DIA-193): a clean synthetic operation with 50
/// checkpoints passes at every index, and each kind of deliberate defect (a leaked file, a leaked buffer, a changed target, a swallowed
/// cancellation, the wrong exception, an unstable checkpoint count) is detected and named.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DIA-007")]
public sealed class CancellationSweepTests
{
    private const int Checkpoints = 50;

    private static readonly int[] s_totals = [201, 202, 399, 400, 401, 9999, 100_000];

    /// <summary>A well-behaved path save: a pooled buffer, a scope temporary file and an atomic save that passes 50 checkpoints.</summary>
    private static void CleanOperation(CancellationSweepContext context)
    {
        using (var buffer = RentedBufferScope.Rent(context))
        {
            using FileStream spill = context.Scope.TemporaryFiles.Create("spill", context.WorkingDirectory);
            AtomicFileWriter.Write(
                context.Scope,
                context.TargetPath,
                stream =>
                {
                    for (int i = 0; i < Checkpoints; i++)
                    {
                        context.Checkpoint();
                        stream.WriteByte((byte)i);
                        spill.WriteByte((byte)i);
                    }
                });
            Assert.IsTrue(buffer.Length >= 1024);
        }
    }

    private static AssertFailedException Sweep(Action<CancellationSweepContext> operation, CancellationSweepOptions? options = null)
    {
        return Assert.ThrowsExactly<AssertFailedException>(() => CancellationSweep.Run(operation, options));
    }

    [TestMethod]
    public void Run_CleanOperationWith50Checkpoints_PassesAtEveryIndex()
    {
        CancellationSweepResult result = CancellationSweep.Run(CleanOperation);

        Assert.AreEqual(Checkpoints, result.CheckpointCount);
        CollectionAssert.AreEqual(Enumerable.Range(1, Checkpoints).ToArray(), result.SweptIndices.ToArray());
        Assert.IsFalse(result.Sampled);
    }

    [TestMethod]
    public async Task RunAsync_CleanAsynchronousOperation_Passes()
    {
        CancellationSweepResult result = await CancellationSweep.RunAsync(async context =>
        {
            await AtomicFileWriter.WriteAsync(
                context.Scope,
                context.TargetPath,
                async (stream, token) =>
                {
                    for (int i = 0; i < 20; i++)
                    {
                        await Task.Yield();
                        context.Checkpoint();
                        await stream.WriteAsync(new byte[] { (byte)i }, token);
                    }
                },
                CancellationToken.None);
        });

        Assert.AreEqual(20, result.CheckpointCount);
        Assert.AreEqual(20, result.SweptIndices.Count);
    }

    [TestMethod]
    public void Run_CancelledRun_SeesTheTokenCancelledAtExactlyTheSweptCheckpoint()
    {
        var observed = new List<(int Index, int Hits)>();

        CancellationSweep.Run(context =>
        {
            for (int i = 0; i < 5; i++)
            {
                if (context.Index > 0)
                {
                    Assert.IsFalse(context.CancellationToken.IsCancellationRequested, "The token is cancelled only when the swept checkpoint is hit.");
                }

                try
                {
                    context.Checkpoint();
                }
                catch (OperationCanceledException)
                {
                    observed.Add((context.Index, context.Checkpoints.Count));
                    throw;
                }
            }
        });

        (int Index, int Hits)[] expected = [(1, 1), (2, 2), (3, 3), (4, 4), (5, 5)];
        CollectionAssert.AreEqual(expected, observed.ToArray());
    }

    [TestMethod]
    public void Run_LeakedFile_IsDetectedAtTheIndicesAfterItsCreation()
    {
        AssertFailedException failure = Sweep(context =>
        {
            context.Checkpoint();
            File.WriteAllText(Path.Combine(context.WorkingDirectory, "leak.tmp"), "x");
            context.Checkpoint();
        });

        StringAssert.Contains(failure.Message, "index 2");
        StringAssert.Contains(failure.Message, "temporary files remain");
        StringAssert.Contains(failure.Message, "leak.tmp");
        Assert.DoesNotContain("index 1:", failure.Message);
    }

    [TestMethod]
    public void Run_RentalThatIsNeverReturned_IsDetected()
    {
        AssertFailedException failure = Sweep(context =>
        {
            _ = context.Scope.Buffers.Rent<byte>(4096);
            context.Checkpoint();
        });

        StringAssert.Contains(failure.Message, "pooled buffers were still rented");
        StringAssert.Contains(failure.Message, "counting run");
    }

    [TestMethod]
    public void Run_TargetOverwrittenInPlace_IsDetected()
    {
        AssertFailedException failure = Sweep(context =>
        {
            File.WriteAllBytes(context.TargetPath, [1, 2, 3]);
            context.Checkpoint();
            context.Checkpoint();
        });

        StringAssert.Contains(failure.Message, "the target file changed");
    }

    [TestMethod]
    public void Run_TargetOverwrittenInPlace_IsAcceptedWhenTheTargetCheckIsOff()
    {
        CancellationSweepResult result = CancellationSweep.Run(
            context =>
            {
                File.WriteAllBytes(context.TargetPath, [1, 2, 3]);
                context.Checkpoint();
            },
            new CancellationSweepOptions { RequireTargetUnchanged = false });

        Assert.AreEqual(1, result.CheckpointCount);
    }

    [TestMethod]
    public void Run_TargetDeleted_IsDetected()
    {
        AssertFailedException failure = Sweep(context =>
        {
            context.Checkpoint();
            File.Delete(context.TargetPath);
            context.Checkpoint();
        });

        StringAssert.Contains(failure.Message, "the target file was deleted");
    }

    [TestMethod]
    public void Run_SwallowedCancellation_IsDetected()
    {
        AssertFailedException failure = Sweep(context =>
        {
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    context.Checkpoint();
                }
                catch (OperationCanceledException)
                {
                    // Deliberate defect: the cancellation is eaten.
                }
            }
        });

        StringAssert.Contains(failure.Message, "swallowed the cancellation");
    }

    [TestMethod]
    public void Run_WrongExceptionType_IsDetectedAndNamed()
    {
        AssertFailedException failure = Sweep(context =>
        {
            try
            {
                context.Checkpoint();
            }
            catch (OperationCanceledException)
            {
                throw new InvalidOperationException("wrapped");
            }
        });

        StringAssert.Contains(failure.Message, "expected OperationCanceledException");
        StringAssert.Contains(failure.Message, "InvalidOperationException");
    }

    [TestMethod]
    public void Run_ExpectedExceptionTypeOption_AcceptsTheConfiguredType()
    {
        CancellationSweepResult result = CancellationSweep.Run(
            context =>
            {
                try
                {
                    context.Checkpoint();
                }
                catch (OperationCanceledException)
                {
                    throw new InvalidOperationException("wrapped");
                }
            },
            new CancellationSweepOptions { ExpectedExceptionType = typeof(InvalidOperationException) });

        Assert.AreEqual(1, result.CheckpointCount);
    }

    [TestMethod]
    public void Run_CancellationWithoutTheCallersToken_IsDetectedUnlessAllowed()
    {
        static void Operation(CancellationSweepContext context)
        {
            try
            {
                context.Checkpoint();
            }
            catch (OperationCanceledException)
            {
                throw new OperationCanceledException("no token");
            }
        }

        AssertFailedException failure = Sweep(Operation);
        StringAssert.Contains(failure.Message, "does not carry the caller's token");

        CancellationSweepResult relaxed = CancellationSweep.Run(Operation, new CancellationSweepOptions { RequireCallerToken = false });
        Assert.AreEqual(1, relaxed.CheckpointCount);
    }

    [TestMethod]
    public void Run_CheckpointCountThatShrinksBetweenRuns_IsDetected()
    {
        AssertFailedException failure = Sweep(context =>
        {
            int hits = context.Index == 0 ? 10 : 4;
            for (int i = 0; i < hits; i++)
            {
                context.Checkpoint();
            }
        });

        StringAssert.Contains(failure.Message, "fewer than in the counting run");
    }

    [TestMethod]
    public void Run_OperationThatFailsWithoutCancellation_ReportsTheCountingRunFailure()
    {
        AssertFailedException failure = Sweep(_ => throw new InvalidOperationException("broken"));

        StringAssert.Contains(failure.Message, "counting run");
        StringAssert.Contains(failure.Message, "broken");
    }

    [TestMethod]
    public void Run_OperationWithoutCheckpoints_Fails()
    {
        AssertFailedException failure = Sweep(_ => { });

        StringAssert.Contains(failure.Message, "passed no checkpoint");
    }

    [TestMethod]
    public void Run_LongOperation_IsSampledToAtMost200IndicesIncludingTheFirstAndTheLast()
    {
        CancellationSweepResult result = CancellationSweep.Run(context =>
        {
            for (int i = 0; i < 1000; i++)
            {
                context.Checkpoint();
            }
        });

        Assert.AreEqual(1000, result.CheckpointCount);
        Assert.IsTrue(result.Sampled);
        Assert.AreEqual(200, result.SweptIndices.Count);
        Assert.AreEqual(1, result.SweptIndices[0]);
        Assert.AreEqual(1000, result.SweptIndices[^1]);
        for (int i = 1; i < result.SweptIndices.Count; i++)
        {
            Assert.IsGreaterThan(result.SweptIndices[i - 1], result.SweptIndices[i]);
        }
    }

    [TestMethod]
    public void Run_MaxIndicesOption_LimitsTheSweep()
    {
        CancellationSweepResult result = CancellationSweep.Run(
            context =>
            {
                for (int i = 0; i < 100; i++)
                {
                    context.Checkpoint();
                }
            },
            new CancellationSweepOptions { MaxIndices = 5 });

        int[] expected = [1, 25, 50, 75, 100];
        CollectionAssert.AreEqual(expected, result.SweptIndices.ToArray());
    }

    [TestMethod]
    public void SelectIndices_IsDeterministicAndStrictlyIncreasing()
    {
        foreach (int total in s_totals)
        {
            int[] first = CancellationSweep.SelectIndices(total, 200);
            int[] second = CancellationSweep.SelectIndices(total, 200);

            CollectionAssert.AreEqual(first, second);
            Assert.AreEqual(200, first.Length);
            Assert.AreEqual(1, first[0]);
            Assert.AreEqual(total, first[^1]);
            for (int i = 1; i < first.Length; i++)
            {
                Assert.IsGreaterThan(first[i - 1], first[i], $"total {total}, position {i}");
            }
        }
    }

    [TestMethod]
    public void Run_ManyFailures_ListsTheFirstOnesAndCountsTheRest()
    {
        AssertFailedException failure = Sweep(context =>
        {
            for (int i = 0; i < 30; i++)
            {
                File.WriteAllText(Path.Combine(context.WorkingDirectory, "leak" + i + ".tmp"), "x");
                context.Checkpoint();
            }
        });

        StringAssert.Contains(failure.Message, "30 checkpoints");
        StringAssert.Contains(failure.Message, "and 20 more");
    }

    [TestMethod]
    public void Run_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CancellationSweep.Run(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CancellationSweep.Run(_ => { }, new CancellationSweepOptions { MaxIndices = 1 }));
        Assert.ThrowsExactly<ArgumentException>(() => CancellationSweep.Run(_ => { }, new CancellationSweepOptions { ExpectedExceptionType = typeof(string) }));
        Assert.ThrowsExactly<ArgumentException>(() => CancellationSweep.Run(_ => { }, new CancellationSweepOptions { TargetFileName = "sub/x.bin" }));
    }

    /// <summary>Rents a pooled buffer from the scope and returns it on disposal, the way a well-behaved operation does.</summary>
    private readonly struct RentedBufferScope : IDisposable
    {
        private readonly PowerSharp.Primitives.Limits.RentedBuffer<byte> _rented;

        private RentedBufferScope(PowerSharp.Primitives.Limits.RentedBuffer<byte> rented)
        {
            _rented = rented;
        }

        public int Length => _rented.Length;

        public static RentedBufferScope Rent(CancellationSweepContext context)
        {
            return new RentedBufferScope(context.Scope.Buffers.Rent<byte>(1024));
        }

        public void Dispose()
        {
            _rented.Dispose();
        }
    }
}
