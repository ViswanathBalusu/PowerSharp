// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Events;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-052")]
public sealed class WorkspaceEventStreamTests
{
    private const string Hide = """{"op":"setSlideHidden","slides":["slide:256"],"hidden":true}""";
    private const string Show = """{"op":"setSlideHidden","slides":["slide:256"],"hidden":false}""";

    // A test waits this long only when it fails.
    private static readonly TimeSpan s_deadline = TimeSpan.FromSeconds(60);

    [TestMethod]
    public async Task Watch_NewSubscriber_GetsTheStateAndThenEachChange()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");

        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id).GetAsyncEnumerator();
        WorkspaceReset reset = await events.NextAsync<WorkspaceReset>();
        Assert.AreSame(await host.GetStateAsync(TestHost.Ann, id), reset.State);
        Task<bool> next = events.MoveNextAsync().AsTask();
        Assert.IsFalse(next.IsCompleted, "Nothing has happened yet.");

        _ = await host.ApplyAsync(TestHost.Ann, id, Hide);

        Assert.IsTrue(await next.WaitAsync(s_deadline));
        WorkspaceUpdate update = Assert.IsExactInstanceOfType<WorkspaceUpdate>(events.Current);
        AgentUiState state = await host.GetStateAsync(TestHost.Ann, id);
        Assert.AreEqual(reset.Sequence + 1, update.Sequence);
        Assert.AreEqual(state.Seq, update.Sequence);
        Assert.AreEqual(state.Workspace.Version, update.Change!.VersionAfter);
        Assert.IsTrue(state.Slides[0].Hidden);
    }

    [TestMethod]
    [Requirement("FR-AGT-074")]
    public async Task Change_IsInTheStateAndDelivered_BeforeTheCallReturns()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        using WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: true, CancellationToken.None);
        using WorkspaceState.Subscription subscription = access.Subscribe(access.State.Current.Seq);

        ApplyResult result = await access.ApplyAsync(TestHost.Request(Hide), OriginScope.User(ChangeChannel.Web), CancellationToken.None);

        Assert.AreEqual(result.VersionAfter, access.State.Current.Workspace.Version);
        Assert.AreEqual(1, subscription.Queue.Count);
    }

    [TestMethod]
    public async Task Watch_WithTheLastSequence_ReplaysWhatWasMissed()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        long start = (await host.GetStateAsync(TestHost.Ann, id)).Seq;
        await ToggleAsync(host, id, 5);
        using var stop = new CancellationTokenSource();

        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, start + 2, stop.Token).GetAsyncEnumerator();

        for (int i = 3; i <= 5; i++)
        {
            Assert.AreEqual(start + i, (await events.NextAsync<WorkspaceUpdate>()).Sequence);
        }

        await HasNoMoreAsync(events, stop, "Everything was delivered.");
    }

    [TestMethod]
    public async Task Watch_OutsideTheWindow_GetsAReset()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options with { Limits = options.Limits with { MaxRetainedWorkspaceEvents = 3 } });
        string id = await host.CreateAsync(TestHost.Ann, "One");
        long start = (await host.GetStateAsync(TestHost.Ann, id)).Seq;
        await ToggleAsync(host, id, 5);

        foreach (long after in (long[])[0, -1, long.MinValue, start, start + 1, start + 6, long.MaxValue])
        {
            await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, after).GetAsyncEnumerator();
            Assert.AreEqual(start + 5, (await events.NextAsync<WorkspaceReset>()).Sequence, "After " + after);
        }

        await using IAsyncEnumerator<WorkspaceEvent> inside = host.WatchAsync(TestHost.Ann, id, start + 2).GetAsyncEnumerator();
        Assert.AreEqual(start + 3, (await inside.NextAsync<WorkspaceUpdate>()).Sequence);
    }

    [TestMethod]
    public async Task Watch_AfterTheWorkspaceWasLoadedAgain_GetsAResetWithAHigherNumber()
    {
        // The clock stands still, so the numbers alone must keep the two lives of the workspace apart.
        var clock = new TestClock();
        AgentHostOptions options = TestHost.Options(clock);
        await using var host = new AgentHost(options with { Session = options.Session with { MaxOpenDecks = 1 } });
        string id = await host.CreateAsync(TestHost.Ann, "One");
        await ToggleAsync(host, id, 3);
        AgentUiState before = await host.GetStateAsync(TestHost.Ann, id);
        string other = await host.CreateAsync(TestHost.Ann, "Other");
        _ = await host.GetStateAsync(TestHost.Ann, other);
        Assert.IsFalse((await host.Workspaces.GetAsync(TestHost.Ann, id)).IsLoaded, "The other workspace took its place.");

        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, before.Seq).GetAsyncEnumerator();
        WorkspaceReset reset = await events.NextAsync<WorkspaceReset>();

        Assert.IsGreaterThan(before.Seq, reset.Sequence);
        Assert.IsTrue(reset.State.Workspace is { CanUndo: false, CanRedo: false, Saved: true });
        Assert.IsTrue(reset.State.Slides[0].Hidden);
    }

    [TestMethod]
    [Requirement("FR-AGT-510")]
    public async Task SlowSubscriber_IsEndedAndHoldsNobodyUp()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options with { Limits = options.Limits with { MaxQueuedEvents = 3 } });
        string id = await host.CreateAsync(TestHost.Ann, "One");
        long start = (await host.GetStateAsync(TestHost.Ann, id)).Seq;
        await using IAsyncEnumerator<WorkspaceEvent> slow = host.WatchAsync(TestHost.Ann, id, start).GetAsyncEnumerator();
        await using IAsyncEnumerator<WorkspaceEvent> fast = host.WatchAsync(TestHost.Ann, id, start).GetAsyncEnumerator();
        Task<bool> first = slow.MoveNextAsync().AsTask();
        for (int i = 1; i <= 6; i++)
        {
            await ToggleAsync(host, id, 1, i);
            Assert.AreEqual(start + i, (await fast.NextAsync<WorkspaceUpdate>()).Sequence);
            if (i == 1)
            {
                Assert.IsTrue(await first.WaitAsync(s_deadline));
            }
        }

        long last = slow.Current.Sequence;
        Assert.AreEqual(start + 1, last);
        Assert.IsFalse(await slow.MoveNextAsync(), "Four events waited, one more than allowed.");

        // It comes back with the last number that it has and misses nothing.
        await using IAsyncEnumerator<WorkspaceEvent> again = host.WatchAsync(TestHost.Ann, id, last).GetAsyncEnumerator();
        Assert.AreEqual(start + 2, (await again.NextAsync<WorkspaceUpdate>()).Sequence);
    }

    [TestMethod]
    [Requirement("FR-AGT-510")]
    public async Task ManyChanges_WithAVanishedSubscriber_KeepBoundedMemory()
    {
        AgentHostOptions options = TestHost.Options();
        const int MaxBytes = 20_000;
        await using var host = new AgentHost(
            options with { Limits = options.Limits with { MaxRetainedWorkspaceEvents = 50, MaxRetainedWorkspaceBytes = MaxBytes, MaxQueuedBytes = MaxBytes } });
        string id = await host.CreateAsync(TestHost.Ann, [.. Enumerable.Range(1, 10).Select(i => "Slide " + i)]);
        using WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: true, CancellationToken.None);

        // Nobody reads it, and nobody disposes it.
        WorkspaceState.Subscription vanished = access.Subscribe(access.State.Current.Seq);
        for (int i = 0; i < 100; i++)
        {
            _ = await access.ApplyAsync(TestHost.Request(i % 2 == 0 ? Hide : Show), OriginScope.User(ChangeChannel.Web), CancellationToken.None);
            (int events, long bytes) = access.State.Retained;
            Assert.IsLessThanOrEqualTo(50, events);
            Assert.IsLessThanOrEqualTo(MaxBytes, bytes);
        }

        Assert.AreEqual(0, vanished.Queue.Count, "What waited for it is let go.");
        Assert.IsNull(await vanished.Queue.TakeAsync(CancellationToken.None));
        Assert.IsFalse(access.State.HasSubscribers);
    }

    [TestMethod]
    public async Task Queue_BytesOverTheLimit_EndsAndLetsGo()
    {
        var queue = new BoundedSendQueue<string>(10, 10, item => item.Length);
        queue.Replay(["a replay does not count, however long it is"]);
        Assert.IsTrue(queue.TryAdd("12345"));
        Assert.IsTrue(queue.TryAdd("67890"));
        Assert.IsNotNull(await queue.TakeAsync(default));
        Assert.AreEqual("12345", await queue.TakeAsync(default));
        Assert.IsTrue(queue.TryAdd("abcde"), "What was taken makes room.");
        Assert.IsFalse(queue.TryAdd("x"));
        Assert.IsFalse(queue.TryAdd(string.Empty));
        Assert.AreEqual(0, queue.Count);
        Assert.IsNull(await queue.TakeAsync(default));
    }

    [TestMethod]
    [Requirement("NFR-AGT-003")]
    public async Task Cancellation_EndsTheStreamAndLetsTheWorkspaceGo()
    {
        var clock = new TestClock();
        await using var host = new AgentHost(TestHost.Options(clock));
        string id = await host.CreateAsync(TestHost.Ann, "One");
        using var source = new CancellationTokenSource();
        IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, cancellationToken: source.Token).GetAsyncEnumerator();
        _ = await events.NextAsync<WorkspaceReset>();
        Task<bool> next = events.MoveNextAsync().AsTask();
        await PassAsync(host, clock, 2 * host.Options.Limits.IdleUnloadTime);
        Assert.IsTrue((await host.Workspaces.GetAsync(TestHost.Ann, id)).IsLoaded, "Somebody watches it.");

        await source.CancelAsync();

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await next);
        await events.DisposeAsync();
        await PassAsync(host, clock, host.Options.Limits.IdleUnloadTime / 2);
        Assert.IsTrue((await host.Workspaces.GetAsync(TestHost.Ann, id)).IsLoaded, "The time counts from the end of the subscription.");
        await PassAsync(host, clock, host.Options.Limits.IdleUnloadTime);
        Assert.IsFalse((await host.Workspaces.GetAsync(TestHost.Ann, id)).IsLoaded);
    }

    [TestMethod]
    public async Task Delete_EndsTheStreamAfterWhatWasSent()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        long start = (await host.GetStateAsync(TestHost.Ann, id)).Seq;
        await ToggleAsync(host, id, 1);
        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, start).GetAsyncEnumerator();
        _ = await events.NextAsync<WorkspaceUpdate>();
        await ToggleAsync(host, id, 1, 2);

        await host.Workspaces.DeleteAsync(TestHost.Ann, id);

        _ = await events.NextAsync<WorkspaceUpdate>();
        Assert.IsFalse(await events.MoveNextAsync());
        await FailsToWatchAsync(host, TestHost.Ann, id, "PSA4101");
    }

    [TestMethod]
    public async Task DisposeOfTheHost_EndsTheStream()
    {
        var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id).GetAsyncEnumerator();
        _ = await events.NextAsync<WorkspaceReset>();
        Task<bool> next = events.MoveNextAsync().AsTask();

        await host.DisposeAsync();

        Assert.IsFalse(await next.WaitAsync(s_deadline));
        _ = await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await host.GetStateAsync(TestHost.Ann, id));
    }

    [TestMethod]
    [Requirement("FR-AGT-023")]
    public async Task ForeignPrincipal_GetsTheErrorOfAMissingWorkspace()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        _ = await host.GetStateAsync(TestHost.Ann, id);
        AgentHostException missing = await FailsToWatchAsync(host, TestHost.Bob, "w_00000000000000000000000000000fff", "PSA4101");

        foreach (string value in (string[])[id, "nonsense", string.Empty])
        {
            AgentHostException foreign = await FailsToWatchAsync(host, TestHost.Bob, value, "PSA4101");
            Assert.AreEqual(missing.Message, foreign.Message);
            foreign = await TestHost.FailsAsync("PSA4101", async () => await host.GetStateAsync(TestHost.Bob, value));
            Assert.AreEqual(missing.Message, foreign.Message);
        }
    }

    [TestMethod]
    [Requirement("FR-AGT-023")]
    public async Task TwoPrincipals_WithTheSameDeck_SeeOnlyTheirOwnChanges()
    {
        await using var host = new AgentHost(TestHost.Options());
        string ann = await host.CreateAsync(TestHost.Ann, "One");
        string bob = await host.CreateAsync(TestHost.Bob, "One");
        AgentUiState ofBob = await host.GetStateAsync(TestHost.Bob, bob);
        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Bob, bob, ofBob.Seq).GetAsyncEnumerator();
        Task<bool> next = events.MoveNextAsync().AsTask();

        await ToggleAsync(host, ann, 5);

        Assert.AreSame(ofBob, await host.GetStateAsync(TestHost.Bob, bob));
        Assert.IsFalse(next.IsCompleted);
        _ = await host.ApplyAsync(TestHost.Bob, bob, Hide);
        Assert.IsTrue(await next.WaitAsync(s_deadline));
        Assert.AreEqual(ofBob.Seq + 1, events.Current.Sequence);
        Assert.AreEqual(TestHost.Bob, ((WorkspaceUpdate)events.Current).Change!.Origin.Principal);
    }

    [TestMethod]
    public async Task ParallelChanges_OfTwoWorkspaces_AreInOrderForEverySubscriber()
    {
        await using var host = new AgentHost(TestHost.Options());
        string[] ids = [await host.CreateAsync(TestHost.Ann, "One"), await host.CreateAsync(TestHost.Ann, "Two")];
        const int Writers = 4;
        const int Changes = 10;
        var readers = new List<Task<string>>();
        foreach (string id in ids)
        {
            AgentUiState start = await host.GetStateAsync(TestHost.Ann, id);
            for (int i = 0; i < 3; i++)
            {
                readers.Add(Task.Run(() => FollowAsync(host, id, start, Writers * Changes)));
            }
        }

        await Task.WhenAll(ids.SelectMany(id => Enumerable.Range(0, Writers).Select(writer => Task.Run(async () =>
        {
            for (int i = 0; i < Changes; i++)
            {
                await host.AddSlideAsync(TestHost.Ann, id, "Slide " + writer + "-" + i);
            }
        }))));

        string[] states = await Task.WhenAll(readers).WaitAsync(s_deadline);
        for (int i = 0; i < states.Length; i++)
        {
            Assert.AreEqual((await host.GetStateAsync(TestHost.Ann, ids[i / 3])).ToJson(), states[i]);
        }
    }

    [TestMethod]
    public async Task RenameAndSave_AreUpdatesWithoutAChange()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        await ToggleAsync(host, id, 1);
        long start = (await host.GetStateAsync(TestHost.Ann, id)).Seq;
        using var stop = new CancellationTokenSource();
        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, start, stop.Token).GetAsyncEnumerator();

        _ = await host.Workspaces.RenameAsync(TestHost.Ann, id, "Other title");
        await host.Workspaces.SaveAsync(TestHost.Ann, id);
        await host.Workspaces.SaveAsync(TestHost.Ann, id);

        WorkspaceUpdate renamed = await events.NextAsync<WorkspaceUpdate>();
        Assert.IsNull(renamed.Change);
        Assert.Contains("""{"op":"replace","path":"/workspace/title","value":"Other title"}""", renamed.Patch!.ToJson());
        WorkspaceUpdate saved = await events.NextAsync<WorkspaceUpdate>();
        Assert.Contains("""{"op":"replace","path":"/workspace/saved","value":true}""", saved.Patch!.ToJson());
        await HasNoMoreAsync(events, stop, "Saving again changes nothing.");
    }

    [TestMethod]
    public void Watch_NullArgument_FailsAtOnce()
    {
        using var stop = new CancellationTokenSource();
        AgentHost host = new(TestHost.Options());
        Assert.AreEqual("principal", Assert.ThrowsExactly<ArgumentNullException>(() => host.WatchAsync(null!, "w", 0, stop.Token)).ParamName);
        Assert.AreEqual("workspaceId", Assert.ThrowsExactly<ArgumentNullException>(() => host.WatchAsync(TestHost.Ann, null!, 0, stop.Token)).ParamName);
    }

    // Applies each event to what it has, as a front end does, and gives the state after so many changes.
    private static async Task<string> FollowAsync(AgentHost host, string id, AgentUiState start, int changes)
    {
        byte[] state = Encoding.UTF8.GetBytes(start.ToJson());
        long sequence = start.Seq;
        long version = start.Workspace.Version;
        await foreach (WorkspaceEvent item in host.WatchAsync(TestHost.Ann, id, sequence))
        {
            WorkspaceUpdate update = Assert.IsExactInstanceOfType<WorkspaceUpdate>(item);
            Assert.AreEqual(++sequence, update.Sequence);
            state = update.Snapshot is { } snapshot ? Encoding.UTF8.GetBytes(snapshot.ToJson()) : State.JsonPatch.Apply(state, update.Patch!.Utf8Json);
            if (update.Change is { } change)
            {
                Assert.AreEqual(version, change.VersionBefore);
                version = change.VersionAfter;
                if (--changes == 0)
                {
                    break;
                }
            }
        }

        return Encoding.UTF8.GetString(state);
    }

    private static async Task HasNoMoreAsync(IAsyncEnumerator<WorkspaceEvent> events, CancellationTokenSource stop, string message)
    {
        Task<bool> next = events.MoveNextAsync().AsTask();
        Assert.IsFalse(next.IsCompleted, message);
        await stop.CancelAsync();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => next);
    }

    private static async Task<AgentHostException> FailsToWatchAsync(AgentHost host, Principal principal, string id, string code)
    {
        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(principal, id).GetAsyncEnumerator();
        return await TestHost.FailsAsync(code, async () => await events.MoveNextAsync());
    }

    private static async Task ToggleAsync(AgentHost host, string id, int times, int first = 1)
    {
        for (int i = first; i < first + times; i++)
        {
            _ = await host.ApplyAsync(TestHost.Ann, id, i % 2 == 1 ? Hide : Show);
        }
    }

    // In steps, so that the timer of the unloader fires as it does in real time.
    private static async Task PassAsync(AgentHost host, TestClock clock, TimeSpan time)
    {
        for (int i = 0; i < 8; i++)
        {
            clock.Advance(time / 8);
            await host.Catalog().WhenIdleAsync();
        }
    }
}
