// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.Extensions.AI;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-097")]
public sealed class RunBudgetTests
{
    [TestMethod]
    public async Task ModelCalls_UsedUp_FailTheRunAndKeepTheChanges()
    {
        await using RunTest test = await CreateAsync(
            Changes(3), new RunBudget { MaxModelCalls = 2 });
        List<AgentEvent> events = await test.RunAsync();
        RunFailed failed = RunTest.AssertFailed(events, "PSA4108");
        Assert.AreEqual((2, 2), (failed.Usage.ModelCalls, failed.Usage.ToolCalls));
        Assert.AreEqual("Title 1", (await test.TitlesAsync())[0]);
        AgentUiState state = await test.StateAsync();
        Assert.AreEqual((RunState.Failed, true), (state.Run!.State, state.Workspace.CanUndo));
        Assert.HasCount(2, state.Run.Versions);
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task ToolCalls_BeyondTheLimit_NoneOfTheAnswerIsExecuted()
    {
        await using RunTest test = await CreateAsync(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "First"))))
                .Turn(turn => turn.RespondWithFunctionCalls(
                    RunTest.Apply("b", RunTest.SetTitle("slide:256", "Second")), RunTest.Apply("c", RunTest.SetTitle("slide:257", "Second")))),
            new RunBudget { MaxToolCalls = 2 });
        List<AgentEvent> events = await test.RunAsync();
        _ = RunTest.AssertFailed(events, "PSA4108");
        CollectionAssert.AreEqual((string[])["First", "Two"], await test.TitlesAsync());

        // The calls that were not made have a result, in the events and in the thread.
        Assert.AreEqual(2, events.OfType<ToolCallResult>().Count(item => item.Result.Contains("notExecuted", StringComparison.Ordinal)));
        Assert.AreEqual(3, (await test.MessagesAsync()).OfType<ToolResultMessage>().Count());
    }

    [TestMethod]
    public async Task Time_Up_FailsTheRunWhileTheModelIsSilent()
    {
        await using RunTest test = await CreateAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()), new RunBudget { MaxDuration = TimeSpan.FromMinutes(3) });
        (IAsyncEnumerator<AgentEvent> events, RunStarted started) = await test.StartUntilAsync<RunStarted>();
        test.Kit.Clock.Advance(TimeSpan.FromMinutes(3) - TimeSpan.FromTicks(1));
        Assert.AreEqual(RunStop.None, test.Host.Runs.Find(TestHost.Ann, started.RunId).Cancellation.Reason);
        test.Kit.Clock.Advance(TimeSpan.FromTicks(1));

        AgentEvent last = started;
        while (await events.MoveNextAsync().AsTask().WaitAsync(RunTest.Patience))
        {
            last = events.Current;
        }

        await events.DisposeAsync();
        RunFailed failed = Assert.IsExactInstanceOfType<RunFailed>(last);
        Assert.AreEqual(("PSA4108", 180_000L), (failed.Code, failed.Usage.DurationMs!.Value));
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public void Time_WhileTheRunWaitsForAPerson_IsNotCounted()
    {
        var clock = new TestClock();
        int ends = 0;
        using var budget = new RunBudgetTracker(new RunBudget { MaxDuration = TimeSpan.FromMinutes(10) }, clock, () => ends++);
        clock.Advance(TimeSpan.FromHours(1));
        budget.Start();
        clock.Advance(TimeSpan.FromMinutes(9));
        budget.Pause();
        clock.Advance(TimeSpan.FromDays(3));
        Assert.AreEqual((0, TimeSpan.FromMinutes(9)), (ends, budget.Elapsed));
        budget.Start();
        clock.Advance(TimeSpan.FromSeconds(59));
        Assert.AreEqual(0, ends);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.AreEqual((1, TimeSpan.FromMinutes(10)), (ends, budget.Elapsed));
    }

    [TestMethod]
    [DataRow(100L, 7L)]
    [DataRow(null, null)]
    [DataRow(0L, 0L)]
    [DataRow(-5L, -5L)]
    public async Task Tokens_ReportedOrNot_AreLimited(long? input, long? output)
    {
        var usage = new UsageContent(new UsageDetails { InputTokenCount = input, OutputTokenCount = output });
        var script = new ChatScript();
        for (int i = 0; i < 30; i++)
        {
            FunctionCallContent call = RunTest.Call("c" + i.ToString(CultureInfo.InvariantCulture), "find_text", """{"query":"nothing"}""");
            _ = script.Turn(turn => turn.RespondWithContents(call, usage));
        }

        foreach (RunBudget budget in (RunBudget[])[new RunBudget { MaxInputTokens = 350 }, new RunBudget { MaxOutputTokens = 20 }])
        {
            await using RunTest test = await CreateAsync(script, budget);
            RunFailed failed = RunTest.AssertFailed(await test.RunAsync(), "PSA4108");
            Assert.IsLessThan(30, failed.Usage.ModelCalls, "A client that reports no usage does not switch the limit off.");
            Assert.AreEqual(Math.Max(0, input ?? 0) * failed.Usage.ModelCalls, failed.Usage.InputTokens, "The totals are what the client reported.");
        }
    }

    [TestMethod]
    public async Task Tokens_Overflow_StaysAtTheMost()
    {
        using var budget = new RunBudgetTracker(new RunBudget { MaxInputTokens = 10 }, new TestClock(), () => { });
        budget.AddTokens(new UsageDetails { InputTokenCount = long.MaxValue }, 0, 0);
        budget.AddTokens(new UsageDetails { InputTokenCount = long.MaxValue }, 0, 0);
        Assert.AreEqual(long.MaxValue, budget.Usage.InputTokens);
        _ = await TestHost.FailsAsync("PSA4108", () => Task.Run(budget.CheckTokens));
    }

    [TestMethod]
    public async Task Answer_WithoutEnd_IsCutOff()
    {
        await using var kit = new AgentTestHost(new EndlessClient(), options => options with { Limits = options.Limits with { MaxModelAnswerBytes = 100_000, MaxQueuedEvents = 100_000 } });
        RunTest test = await RunTest.CreateAsync(kit);
        List<AgentEvent> events = await test.RunAsync();
        _ = RunTest.AssertFailed(events, "PSA4108");
        Assert.IsLessThanOrEqualTo(100_000, events.OfType<TextDelta>().Sum(item => item.Text.Length));
        Assert.HasCount(2, await test.MessagesAsync());
        await test.AssertFreeAsync();
    }

    private static Task<RunTest> CreateAsync(ChatScript script, RunBudget budget)
    {
        return RunTest.CreateAsync(new AgentTestHost(script, options => options with { Budget = budget }));
    }

    private static ChatScript Changes(int count)
    {
        var script = new ChatScript();
        for (int i = 0; i < count; i++)
        {
            string number = i.ToString(CultureInfo.InvariantCulture);
            _ = script.Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("c" + number, RunTest.SetTitle("slide:256", "Title " + number))));
        }

        return script;
    }

    private sealed class EndlessClient : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
                yield return new ChatResponseUpdate(ChatRole.Assistant, new string('x', 1_000));
            }
        }

        public object? GetService(Type serviceType, object? serviceKey = null)
        {
            return null;
        }

        public void Dispose()
        {
            // It holds nothing.
        }
    }
}
