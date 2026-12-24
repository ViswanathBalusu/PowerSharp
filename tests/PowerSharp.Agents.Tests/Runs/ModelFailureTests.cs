// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net.Http;
using Microsoft.Extensions.AI;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-099")]
public sealed class ModelFailureTests
{
    private const string Key = "sk-live-0123456789";
    private const string Address = "https://models.internal.example/v1";

    [TestMethod]
    public async Task Failure_BeforeTheFirstText_IsRetriedAfterAWait()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Turn(turn => turn.Throw(Broken())).Turn(turn => turn.Cancel()).Respond("Hello."));
        List<TimeSpan> waits = Follow(test);
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        CollectionAssert.AreEqual((TimeSpan[])[TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)], waits);
        Assert.AreEqual(3, ((RunFinished)events[^1]).Usage.ModelCalls, "A failed call counts too.");
        Assert.AreEqual(3000, ((RunFinished)events[^1]).Usage.DurationMs);
        Assert.IsEmpty(test.Kit.Failures);
    }

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(2, 3)]
    public async Task Failure_EachTime_EndsTheRunWithoutASecret(int retries, int calls)
    {
        var script = new ChatScript();
        for (int i = 0; i < calls; i++)
        {
            _ = script.Turn(turn => turn.Throw(Broken()));
        }

        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(script, options => options with { Budget = options.Budget with { MaxModelRetries = retries } }));
        _ = Follow(test);
        List<AgentEvent> events = await test.RunAsync();
        _ = RunTest.AssertFailed(events, "PSA4109");
        test.Model.VerifyAllConsumed();
        await AssertNoSecretAsync(test, events);
        Assert.Contains(Key, test.Kit.Failures.Single().Message);
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task Failure_WithASlowLog_IsInTheLogBeforeTheRunHasEnded()
    {
        int told = 0;
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(new ChatScript().Turn(turn => turn.Throw(Broken())), options => options with
        {
            Budget = options.Budget with { MaxModelRetries = 0 },
            RunFailure = (_, _) =>
            {
                Thread.Sleep(200);
                _ = Interlocked.Increment(ref told);
            },
        }));
        _ = RunTest.AssertFailed(await test.RunAsync(), "PSA4109");
        Assert.AreEqual(1, Volatile.Read(ref told));
        await test.AssertFreeAsync();
        Assert.AreEqual(1, Volatile.Read(ref told), "The operator is told once.");
    }

    [TestMethod]
    public async Task Failure_AfterTheFirstText_IsNotRetriedAndKeepsTheText()
    {
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript().Turn(turn => turn.StreamText("Half ", "an answer").ThrowAfterChunks(1, Broken())).Respond("Never asked for."));
        List<AgentEvent> events = await test.RunAsync();
        _ = RunTest.AssertFailed(events, "PSA4109");
        Assert.AreEqual(1, test.Model.ConsumedTurnCount);
        Assert.AreEqual("Half ", ((AssistantMessage)(await test.MessagesAsync())[^1]).Text);
        await AssertNoSecretAsync(test, events);
    }

    [TestMethod]
    public async Task Failure_AfterChanges_KeepsThem()
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "New")))).Turn(turn => turn.Throw(Broken())),
            options => options with { Budget = options.Budget with { MaxModelRetries = 0 } }));
        _ = RunTest.AssertFailed(await test.RunAsync(), "PSA4109");
        AgentUiState state = await test.StateAsync();
        Assert.AreEqual((RunState.Failed, true, true), (state.Run!.State, state.Workspace.CanUndo, state.Workspace.Saved));
        Assert.AreEqual("New", (await test.TitlesAsync())[0]);
    }

    [TestMethod]
    public async Task Failure_ReportedAsContent_IsAFailure()
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript().Turn(turn => turn.RespondWithContents(new ErrorContent("The key " + Key + " is not valid."))),
            options => options with { Budget = options.Budget with { MaxModelRetries = 0 } }));
        List<AgentEvent> events = await test.RunAsync();
        _ = RunTest.AssertFailed(events, "PSA4109");
        await AssertNoSecretAsync(test, events);
    }

    [TestMethod]
    public async Task Factory_Fails_EndsTheRun()
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(new ChatScript(), options => options with { ChatClientFactory = _ => throw Broken() }));
        List<AgentEvent> events = await test.RunAsync();
        _ = RunTest.AssertFailed(events, "PSA4109");
        await AssertNoSecretAsync(test, events);
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task Cancel_DuringTheWait_EndsTheRun()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Turn(turn => turn.Throw(Broken())).Respond("Never asked for."));
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        test.Host.Runs.Hook = point =>
        {
            if (point == "retry")
            {
                waiting.SetResult();
            }
        };
        (IAsyncEnumerator<AgentEvent> events, RunStarted started) = await test.StartUntilAsync<RunStarted>();
        await waiting.Task.WaitAsync(RunTest.Patience);
        await test.Host.CancelRunAsync(TestHost.Ann, started.RunId).AsTask().WaitAsync(RunTest.Patience);
        await events.DisposeAsync();
        Assert.AreEqual(RunState.Cancelled, (await test.StateAsync()).Run!.State);
        Assert.AreEqual(1, test.Model.ConsumedTurnCount);
    }

    private static HttpRequestException Broken()
    {
        return new HttpRequestException("POST " + Address + " failed: the key " + Key + " is not valid.", new InvalidOperationException(Key));
    }

    // Moves the clock on when the run waits, and notes how long it had to wait.
    private static List<TimeSpan> Follow(RunTest test)
    {
        var waits = new List<TimeSpan>();
        test.Host.Runs.Hook = point =>
        {
            if (point == "retry")
            {
                var wait = TimeSpan.FromSeconds(1 << waits.Count);
                waits.Add(wait);
                int before = test.Kit.Clock.ActiveTimerCount;
                test.Kit.Clock.Advance(wait - TimeSpan.FromTicks(1));
                Assert.AreEqual(before, test.Kit.Clock.ActiveTimerCount);
                test.Kit.Clock.Advance(TimeSpan.FromTicks(1));
                Assert.IsLessThan(before, test.Kit.Clock.ActiveTimerCount);
            }
        };
        return waits;
    }

    private static async Task AssertNoSecretAsync(RunTest test, List<AgentEvent> events)
    {
        string all = string.Concat(events.Select(item => item.ToJson() + item)) + (await test.StateAsync()).ToJson() + string.Concat(await test.MessagesAsync());
        Assert.DoesNotContain(Key, all);
        Assert.DoesNotContain("models.internal", all);
    }
}
