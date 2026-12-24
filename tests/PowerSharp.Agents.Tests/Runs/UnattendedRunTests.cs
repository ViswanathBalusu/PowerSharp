// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Interactions;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

/// <summary>Runs that go on when their reader is gone, and for how long.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-104")]
[Requirement("FR-AGT-505")]
public sealed class UnattendedRunTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromMinutes(10);

    [TestMethod]
    public async Task ReaderWhoComesBack_GetsWhatWasMissed()
    {
        await using RunTest test = await CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "New")))).Respond("Done."));
        (IAsyncEnumerator<AgentEvent> events, RunStarted started) = await test.StartUntilAsync<RunStarted>(test.Request(channel: ChangeChannel.A2A));
        await events.DisposeAsync();
        List<AgentEvent> rest = await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, started.RunId, started.Sequence));
        Assert.AreEqual(RunOutcome.Completed, Assert.IsInstanceOfType<RunFinished>(rest[^1]).Outcome);
        CollectionAssert.AreEqual(Enumerable.Range(2, rest.Count).Select(number => (long)number).ToArray(), rest.Select(item => item.Sequence).ToArray());
        CollectionAssert.AreEqual((string[])["New", "Two"], await test.TitlesAsync());

        List<AgentEvent> tail = await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, started.RunId, rest[^2].Sequence));
        Assert.AreSame(rest[^1], Assert.ContainsSingle(tail));
    }

    [TestMethod]
    public async Task NumberThatIsNotKept_BeginsWithTheState()
    {
        await using RunTest test = await CreateAsync(
            new ChatScript().Turn(turn => turn.StreamText("a", "b", "c", "d", "e", "f")), new AgentHostLimits { MaxRetainedRunEvents = 3 });
        List<AgentEvent> all = await test.RunAsync(channel: ChangeChannel.A2A);
        List<AgentEvent> again = await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, all[0].RunId, 1));
        Assert.IsInstanceOfType<StateSnapshot>(again[0]);
        Assert.AreEqual(all[^1].Sequence, again[^1].Sequence);
        Assert.HasCount(2, again);
        Assert.HasCount(3, await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, all[0].RunId, all[^1].Sequence - 3)));
    }

    [TestMethod]
    public async Task NobodyForTheWholeTime_CancelsTheRun()
    {
        await using RunTest test = await CreateAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()));
        (IAsyncEnumerator<AgentEvent> events, RunStarted started) = await test.StartSilentAsync(test.Request(channel: ChangeChannel.A2A));

        // With a reader the time does not count.
        test.Kit.Clock.Advance(s_limit * 2);
        await events.DisposeAsync();
        AgentRun run = test.Host.Runs.Find(TestHost.Ann, started.RunId);
        test.Kit.Clock.Advance(s_limit - TimeSpan.FromSeconds(1));
        Assert.AreEqual(RunStop.None, run.Cancellation.Reason);

        // Somebody looks in, and the time begins again.
        await using (IAsyncEnumerator<AgentEvent> visitor = test.Host.AttachAsync(TestHost.Ann, started.RunId).GetAsyncEnumerator())
        {
            Assert.IsTrue(await visitor.MoveNextAsync());
            test.Kit.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        test.Kit.Clock.Advance(s_limit - TimeSpan.FromSeconds(1));
        Assert.AreEqual(RunStop.None, run.Cancellation.Reason);
        test.Kit.Clock.Advance(TimeSpan.FromSeconds(1));
        RunTest.AssertCancelled(await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, started.RunId)));
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task WaitingForAPerson_DoesNotCount()
    {
        await using RunTest test = await CreateAsync(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", InteractionSteps.DeleteFirst))).Respond("Done."));
        (List<AgentEvent> asked, _) = await test.AskAsync(ChangeChannel.A2A);
        test.Kit.Clock.Advance(s_limit * 2);
        InteractionSteps.AssertCompleted(await test.AnswerAsync(asked, InteractionSteps.Yes));
        CollectionAssert.AreEqual((string[])["Two"], await test.TitlesAsync());
    }

    [TestMethod]
    [DataRow(ChangeChannel.AgUi, true)]
    [DataRow(ChangeChannel.A2A, false)]
    public async Task ReaderWhoLeaves_CancelsTheRunUnlessTheDoorAllowsIt(ChangeChannel channel, bool isCancelled)
    {
        await using RunTest test = await CreateAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()));
        (IAsyncEnumerator<AgentEvent> events, RunStarted started) = await test.StartSilentAsync(test.Request(channel: channel));
        await events.DisposeAsync();
        Assert.AreEqual(isCancelled ? RunStop.Cancelled : RunStop.None, test.Host.Runs.Find(TestHost.Ann, started.RunId).Cancellation.Reason);
        await test.Host.CancelRunAsync(TestHost.Ann, started.RunId).AsTask().WaitAsync(RunTest.Patience);
    }

    private static Task<RunTest> CreateAsync(ChatScript script, AgentHostLimits? limits = null)
    {
        // The budget of time is longer than what is tested here.
        return RunTest.CreateAsync(new AgentTestHost(
            script, options => options with { Limits = limits ?? options.Limits, Budget = options.Budget with { MaxDuration = TimeSpan.FromHours(5) } }));
    }
}
