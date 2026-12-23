// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Workspaces;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-022")]
[Requirement("NFR-AGT-009")]
public sealed class WorkspaceLockTests
{
    [TestMethod]
    public async Task Enter_WriterWaits_LaterReadersComeAfterIt()
    {
        var workspaceLock = new WorkspaceLock();
        WorkspaceLock.Holder reader = await workspaceLock.EnterAsync(exclusive: false, CancellationToken.None);
        WorkspaceLock.Holder second = await workspaceLock.EnterAsync(exclusive: false, CancellationToken.None);
        Task<WorkspaceLock.Holder> writer = workspaceLock.EnterAsync(exclusive: true, CancellationToken.None).AsTask();
        Task<WorkspaceLock.Holder> late = workspaceLock.EnterAsync(exclusive: false, CancellationToken.None).AsTask();
        reader.Dispose();
        reader.Dispose();
        Assert.IsFalse(writer.IsCompleted, "Disposing a holder twice must not give back the share of another.");
        Assert.IsFalse(late.IsCompleted);
        Assert.IsNull(workspaceLock.TryEnterExclusive());

        second.Dispose();
        WorkspaceLock.Holder written = await writer;
        Assert.IsFalse(late.IsCompleted);
        written.Dispose();
        (await late).Dispose();
        workspaceLock.TryEnterExclusive()!.Dispose();
    }

    [TestMethod]
    public async Task Enter_CancelledWhileWaiting_LeavesNothingBehind()
    {
        var workspaceLock = new WorkspaceLock();
        using var cancellation = new CancellationTokenSource();
        WorkspaceLock.Holder reader = await workspaceLock.EnterAsync(exclusive: false, CancellationToken.None);
        Task<WorkspaceLock.Holder> writer = workspaceLock.EnterAsync(exclusive: true, cancellation.Token).AsTask();
        Task<WorkspaceLock.Holder> late = workspaceLock.EnterAsync(exclusive: false, CancellationToken.None).AsTask();

        await cancellation.CancelAsync();

        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => writer);
        (await late).Dispose();
        reader.Dispose();
        workspaceLock.TryEnterExclusive()!.Dispose();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await workspaceLock.EnterAsync(exclusive: true, cancellation.Token));
    }

    [TestMethod]
    public async Task Downgrade_Writer_LetsWaitingReadersIn()
    {
        var workspaceLock = new WorkspaceLock();
        WorkspaceLock.Holder holder = await workspaceLock.EnterAsync(exclusive: true, CancellationToken.None);
        Task<WorkspaceLock.Holder> reader = workspaceLock.EnterAsync(exclusive: false, CancellationToken.None).AsTask();

        holder.Downgrade();

        WorkspaceLock.Holder other = await reader;
        holder.Dispose();
        Assert.IsNull(workspaceLock.TryEnterExclusive());
        other.Dispose();
        Assert.IsNotNull(workspaceLock.TryEnterExclusive());
    }

    [TestMethod]
    public async Task Enter_RandomReadersAndWriters_NeverOverlap()
    {
        var workspaceLock = new WorkspaceLock();
        int readers = 0;
        int writers = 0;
        int entered = 0;
        int cancelled = 0;
        int[] seeds = [.. Enumerable.Range(0, 8).Select(index => 4100 + index)];
        await Parallel.ForEachAsync(seeds, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (seed, token) =>
        {
            Random random = TestRandom.CreateWithSeed(seed);
            for (int i = 0; i < 500; i++)
            {
                bool exclusive = random.Next(4) == 0;
                using var cancellation = new CancellationTokenSource();
                ValueTask<WorkspaceLock.Holder> enter = workspaceLock.EnterAsync(exclusive, cancellation.Token);
                if (random.Next(5) == 0)
                {
                    await cancellation.CancelAsync();
                }

                try
                {
                    using WorkspaceLock.Holder holder = await enter;
                    if (exclusive)
                    {
                        Assert.AreEqual(1, Interlocked.Increment(ref writers));
                        Assert.AreEqual(0, Volatile.Read(ref readers));
                        await Task.Yield();
                        _ = Interlocked.Decrement(ref writers);
                    }
                    else
                    {
                        _ = Interlocked.Increment(ref readers);
                        Assert.AreEqual(0, Volatile.Read(ref writers));
                        await Task.Yield();
                        _ = Interlocked.Decrement(ref readers);
                    }

                    _ = Interlocked.Increment(ref entered);
                }
                catch (OperationCanceledException)
                {
                    _ = Interlocked.Increment(ref cancelled);
                }
            }
        });

        Assert.AreEqual(4000, entered + cancelled);
        Assert.IsNotNull(workspaceLock.TryEnterExclusive(), "Nobody may be left in the lock.");
    }

    [TestMethod]
    public async Task Read_WhileBatchesAreApplied_SeesOneVersionAndWholeBatches()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        ApplyRequest one = TestHost.AddSlide("Pair");
        var pair = new ApplyRequest([.. one.Operations, .. one.Operations]);

        async Task WriteAsync()
        {
            for (int i = 0; i < 10; i++)
            {
                using WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: true, CancellationToken.None);
                Assert.AreEqual(ApplyStatus.Applied, (await access.ApplyAsync(pair, OriginScope.User(ChangeChannel.Web), CancellationToken.None)).Status);
            }
        }

        async Task ReadAsync()
        {
            for (int i = 0; i < 40; i++)
            {
                using WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: false, CancellationToken.None);
                (long version, int slides) = await access.ReadAsync(deck => (deck.Version, deck.Slides.Count), CancellationToken.None);
                await Task.Yield();
                Assert.AreEqual((version, slides), await access.ReadAsync(deck => (deck.Version, deck.Slides.Count), CancellationToken.None));
                Assert.AreEqual(0, slides % 2, "A batch adds two slides.");
            }
        }

        await Task.WhenAll(Task.Run(WriteAsync), Task.Run(ReadAsync), Task.Run(ReadAsync), Task.Run(ReadAsync));

        using WorkspaceAccess reader = await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: false, CancellationToken.None);
        Assert.AreEqual(20, await reader.ReadAsync(deck => deck.Slides.Count, CancellationToken.None));
        _ = await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await reader.ApplyAsync(pair, OriginScope.User(ChangeChannel.Web), CancellationToken.None));
    }
}
