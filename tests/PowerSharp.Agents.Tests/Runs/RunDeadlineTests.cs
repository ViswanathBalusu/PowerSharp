// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Interactions;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

/// <summary>Runs whose sign-in ends while they work (decision D-149).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-104")]
[Requirement("FR-AGT-256")]
public sealed class RunDeadlineTests
{
    private static readonly TimeSpan s_minute = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan s_second = TimeSpan.FromSeconds(1);

    [TestMethod]
    [DataRow(ChangeChannel.AgUi)]
    [DataRow(ChangeChannel.A2A)]
    public async Task SignInThatEnds_FailsTheRunAndKeepsItsChanges(ChangeChannel channel)
    {
        await using RunTest test = await CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "New")))).Turn(turn => turn.WaitForCancellation()));
        Task<List<AgentEvent>> reading = RunTest.ReadAsync(test.Host.StartRunAsync(test.Request(channel: channel) with { WorkUntil = test.Kit.Clock.GetUtcNow() + s_minute }));
        await WaitForModelAsync(test, 2);
        AgentRun run = await FindAsync(test);
        test.Kit.Clock.Advance(s_minute - s_second);
        Assert.AreEqual(RunStop.None, run.Cancellation.Reason);
        test.Kit.Clock.Advance(s_second);
        Assert.AreEqual(RunStop.SignedOut, run.Cancellation.Reason);
        RunFailed failed = RunTest.AssertFailed(await reading, "PSA4108");
        Assert.Contains("sign-in", failed.Message);
        Assert.Contains("Sign in again", failed.Hint!);
        CollectionAssert.AreEqual((string[])["New", "Two"], await test.TitlesAsync());
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task SignInThatHasEnded_LetsNothingHappen()
    {
        await using RunTest test = await CreateAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()));
        _ = RunTest.AssertFailed(await RunTest.ReadAsync(test.Host.StartRunAsync(test.Request() with { WorkUntil = test.Kit.Clock.GetUtcNow() })), "PSA4108");
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task WaitingForAPerson_NeedsNoSignIn_AndTheAnswerBringsItsOwn()
    {
        await using RunTest test = await CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", InteractionSteps.DeleteFirst))).Turn(turn => turn.WaitForCancellation()));
        DateTimeOffset start = test.Kit.Clock.GetUtcNow();
        List<AgentEvent> asked = await RunTest.ReadAsync(test.Host.StartRunAsync(test.Request(channel: ChangeChannel.A2A) with { WorkUntil = start + s_minute }));
        Interaction question = InteractionSteps.GetQuestion(asked);
        AgentRun run = await FindAsync(test);
        test.Kit.Clock.Advance(s_minute * 5);
        Assert.AreEqual(RunStop.None, run.Cancellation.Reason);

        var answer = new ResumeRequest(TestHost.Ann, run.Id, [InteractionSteps.Answer(question.Id, InteractionSteps.Yes)]) { WorkUntil = start + (s_minute * 6) };
        Task<List<AgentEvent>> reading = RunTest.ReadAsync(test.Host.ResumeRunAsync(answer));
        await WaitForModelAsync(test, 2);
        test.Kit.Clock.Advance(s_minute - s_second);
        Assert.AreEqual(RunStop.None, run.Cancellation.Reason);
        test.Kit.Clock.Advance(s_second);
        Assert.AreEqual("PSA4108", Assert.IsInstanceOfType<RunFailed>((await reading)[^1]).Code);
        CollectionAssert.AreEqual((string[])["Two"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task LaterSignIn_LetsTheRunGoOn_AndAnEarlierOneChangesNothing()
    {
        await using RunTest test = await CreateAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()));
        DateTimeOffset start = test.Kit.Clock.GetUtcNow();
        (IAsyncEnumerator<AgentEvent> events, RunStarted started) = await test.StartSilentAsync(test.Request(channel: ChangeChannel.A2A) with { WorkUntil = start + s_minute });
        await using (events)
        {
            AgentRun run = await FindAsync(test);
            test.Host.ExtendRun(TestHost.Ann, started.RunId, DateTimeOffset.MinValue);
            test.Host.ExtendRun(TestHost.Ann, started.RunId, start + (s_minute * 2));
            test.Host.ExtendRun(TestHost.Ann, started.RunId, start + s_minute);
            Assert.AreEqual("PSA4101", Assert.ThrowsExactly<AgentHostException>(() => test.Host.ExtendRun(TestHost.Bob, started.RunId, null)).Code.ToString());
            test.Kit.Clock.Advance((s_minute * 2) - s_second);
            Assert.AreEqual(RunStop.None, run.Cancellation.Reason);

            // Longer than one timer lasts.
            test.Host.ExtendRun(TestHost.Ann, started.RunId, start + TimeSpan.FromDays(60));
            for (int day = 0; day < 59; day++)
            {
                test.Kit.Clock.Advance(TimeSpan.FromDays(1));
            }

            Assert.AreEqual(RunStop.None, run.Cancellation.Reason);
            test.Host.ExtendRun(TestHost.Ann, started.RunId, null);
            test.Host.ExtendRun(TestHost.Ann, started.RunId, start + s_minute);
            test.Kit.Clock.Advance(TimeSpan.FromDays(100));
            Assert.AreEqual(RunStop.None, run.Cancellation.Reason);
            await test.Host.CancelRunAsync(TestHost.Ann, started.RunId).AsTask().WaitAsync(RunTest.Patience);
            test.Host.ExtendRun(TestHost.Ann, started.RunId, null);
        }
    }

    private static async Task<AgentRun> FindAsync(RunTest test)
    {
        return test.Host.Runs.Find(TestHost.Ann, (await test.StateAsync()).Run!.Id);
    }

    private static async Task WaitForModelAsync(RunTest test, int turns)
    {
        Assert.IsTrue(await Task.Run(() => SpinWait.SpinUntil(() => test.Model.ConsumedTurnCount >= turns, RunTest.Patience)), "The model was not asked.");
    }

    // The other limits of time are out of the way.
    private static Task<RunTest> CreateAsync(ChatScript script)
    {
        return RunTest.CreateAsync(new AgentTestHost(
            script,
            options => options with
            {
                Budget = options.Budget with { MaxDuration = Timeout.InfiniteTimeSpan },
            }));
    }
}
