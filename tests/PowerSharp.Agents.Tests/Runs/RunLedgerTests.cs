// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Interactions;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

/// <summary>What the host remembers of runs, also when their workspace knows them no more.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-253")]
[Requirement("FR-AGT-262")]
public sealed class RunLedgerTests
{
    private static readonly Principal s_bob = new("bob");

    [TestMethod]
    public async Task Run_IsRemembered_FromItsStartToItsEnd()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()));
        (IAsyncEnumerator<AgentEvent> events, RunStarted started) = await test.StartSilentAsync(test.Request(channel: ChangeChannel.A2A));
        await events.DisposeAsync();
        RunRecord present = test.Host.FindRun(TestHost.Ann, started.RunId)!;
        Assert.AreEqual(RunState.Running, present.State);
        Assert.IsTrue(present.IsActive);
        Assert.AreEqual(ChangeChannel.A2A, present.Channel);
        Assert.IsGreaterThanOrEqualTo(started.Sequence, present.Sequence);

        test.Kit.Clock.Advance(TimeSpan.FromMinutes(1));
        await test.Host.CancelRunAsync(TestHost.Ann, started.RunId);
        RunRecord ended = test.Host.FindRun(TestHost.Ann, started.RunId)!;
        Assert.AreEqual(RunState.Cancelled, ended.State);
        Assert.IsNull(ended.Failure);
        Assert.AreEqual(ended.StartedAt + TimeSpan.FromMinutes(1), ended.ChangedAt);
        Assert.AreEqual(present.WorkspaceId, ended.WorkspaceId);
    }

    [TestMethod]
    public async Task EarlierRun_IsStillThere_AndNobodyElseSeesIt()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Respond("One.").Respond("Two."));
        string first = (await test.RunAsync())[0].RunId;
        string second = (await test.RunAsync())[0].RunId;
        CollectionAssert.AreEqual((string[])[first, second], test.Host.GetRuns(TestHost.Ann).Select(run => run.Id).ToArray());
        Assert.AreEqual(RunState.Completed, test.Host.FindRun(TestHost.Ann, first)!.State);
        Assert.IsNull(test.Host.FindRun(s_bob, first));
        Assert.IsNull(test.Host.FindRun(TestHost.Ann, "r_no"));
        Assert.IsEmpty(test.Host.GetRuns(s_bob));

        await test.Host.Workspaces.DeleteAsync(TestHost.Ann, test.Host.FindRun(TestHost.Ann, first)!.WorkspaceId);
        Assert.IsEmpty(test.Host.GetRuns(TestHost.Ann));
    }

    [TestMethod]
    public async Task FailedRun_SaysWhy()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Turn(turn => turn.Throw(new InvalidOperationException("a secret address"))));
        List<AgentEvent> events = await test.RunAsync();
        RunRecord run = test.Host.FindRun(TestHost.Ann, events[0].RunId)!;
        Assert.AreEqual(RunState.Failed, run.State);
        RunFailed failed = Assert.IsInstanceOfType<RunFailed>(events[^1]);
        Assert.AreEqual(failed.Code, run.Failure!.Code);
        Assert.AreEqual(failed.Message, run.Failure.Message);
        Assert.DoesNotContain("secret", run.Failure.Message);
    }

    [TestMethod]
    public async Task WaitForRun_EndsWhenTheRunRests()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("call_1", "apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide:256"]}]}""")))
            .Turn(turn => turn.WaitForCancellation()));
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        string run = asked[0].RunId;
        await test.Host.WaitForRunAsync(TestHost.Ann, run);

        // Nobody reads the rest, and whoever waits is no reader.
        IAsyncEnumerator<AgentEvent> events = test.Host.ResumeRunAsync(
            new ResumeRequest(TestHost.Ann, run, [new InteractionResponse(question.Id, InteractionStatus.Resolved, System.Text.Json.JsonElement.Parse("""{"approved":true}"""))])).GetAsyncEnumerator();
        Assert.IsTrue(await events.MoveNextAsync());
        Task working = test.Host.WaitForRunAsync(TestHost.Ann, run).AsTask();
        Assert.IsFalse(working.IsCompleted);
        await events.DisposeAsync();
        await working.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.AreEqual(RunState.Cancelled, test.Host.FindRun(TestHost.Ann, run)!.State);
        await test.Host.WaitForRunAsync(TestHost.Ann, run);
        _ = await Assert.ThrowsExactlyAsync<AgentHostException>(() => test.Host.WaitForRunAsync(s_bob, run).AsTask());
        _ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => test.Host.WaitForRunAsync(TestHost.Ann, null!).AsTask());
    }

    [TestMethod]
    public void Ledger_ForgetsTheOldestThatEnded_AndNoneThatGoesOn()
    {
        var ledger = new RunLedger(maxPerPrincipal: 2, maxRuns: 3);
        AgentRun[] runs = [.. Enumerable.Range(0, 4).Select(i => Create(TestHost.Ann, i))];
        ledger.Begin(runs[0]);
        ledger.Begin(runs[1]);
        End(ledger, runs[1]);
        ledger.Begin(runs[2]);
        CollectionAssert.AreEqual((string[])["r_0", "r_2"], ledger.List(TestHost.Ann).Select(run => run.Id).ToArray());

        AgentRun[] others = [Create(s_bob, 10), Create(s_bob, 11)];
        ledger.Begin(others[0]);
        End(ledger, runs[2]);
        ledger.Begin(others[1]);
        CollectionAssert.AreEqual((string[])["r_0"], ledger.List(TestHost.Ann).Select(run => run.Id).ToArray());
        Assert.HasCount(2, ledger.List(s_bob));

        // Its end is no way back for a run that is forgotten.
        ledger.Drop(TestHost.Ann, "w_0");
        End(ledger, runs[0]);
        Assert.IsEmpty(ledger.List(TestHost.Ann));
        runs[3].Release();
        others[0].Release();
        others[1].Release();
    }

    private static AgentRun Create(Principal principal, int number)
    {
        return new AgentRun(new RunContext(principal, "w_" + number, "t", "r_" + number, ChangeChannel.A2A), new AgentHostOptions { ChatClientFactory = _ => null! }, null);
    }

    private static void End(RunLedger ledger, AgentRun run)
    {
        run.State = RunState.Completed;
        run.Finish(new RunFinished(RunOutcome.Completed, [], new RunUsage()));
        ledger.End(run);
        run.Release();
    }
}
