// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Interactions;

/// <summary>A run that waits for a person, and what makes it go on.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-131")]
[Requirement("FR-AGT-132")]
[Requirement("FR-AGT-133")]
[Requirement("FR-AGT-142")]
public sealed class ResumeTests
{
    [TestMethod]
    public async Task Ask_SavesAndLetsOthersWork()
    {
        await using RunTest test = await RunTest.CreateAsync(DeleteThen("Done."));
        (List<AgentEvent> events, Interaction question) = await test.AskAsync();
        RunTest.AssertStarted(events);
        Assert.AreEqual(InteractionKind.Approval, question.Kind);
        Assert.AreEqual("a", question.ToolCallId);
        Assert.AreEqual(test.Kit.Clock.GetUtcNow() + TimeSpan.FromMinutes(30), question.ExpiresAt);

        // The thread has the call of the model already, and the workspace is saved and free.
        IReadOnlyList<ThreadMessage> messages = await test.MessagesAsync();
        Assert.AreEqual("a", ((AssistantMessage)messages[^1]).ToolCalls.Single().Id);
        await test.UserEditAsync("slide:257", "Edited");
        CollectionAssert.AreEqual((string[])["One", "Edited"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Resume_Approved_GoesOnAsTheSameRun()
    {
        await using RunTest test = await RunTest.CreateAsync(DeleteThen("Done."));
        (List<AgentEvent> asked, _) = await test.AskAsync();
        List<AgentEvent> events = await test.AnswerAsync(asked, InteractionSteps.Yes);
        InteractionSteps.AssertCompleted(events);
        Assert.IsFalse(events.ResultOf("a").IsError);
        CollectionAssert.AreEqual((string[])["Two"], await test.TitlesAsync());
        AgentUiState state = await test.StateAsync();
        Assert.IsEmpty(state.Interactions);
        Assert.AreEqual(RunState.Completed, state.Run!.State);
        Assert.AreEqual(2, state.Run.Usage.ModelCalls, "The usage goes on, too.");
        await test.AssertFreeAsync();

        // Who follows the whole run has got one stream without a gap.
        List<AgentEvent> all = await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, asked[0].RunId));
        CollectionAssert.AreEqual(asked.Concat(events).ToArray(), all);
    }

    [TestMethod]
    public async Task Attach_WhileItWaits_FollowsUpToTheEndOfTheRun()
    {
        await using RunTest test = await RunTest.CreateAsync(DeleteThen("Done."));
        (List<AgentEvent> asked, _) = await test.AskAsync();
        Task<List<AgentEvent>> follower = RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, asked[0].RunId, asked[^1].Sequence));
        List<AgentEvent> events = await test.AnswerAsync(asked, InteractionSteps.Yes);
        CollectionAssert.AreEqual(events, await follower);
    }

    [TestMethod]
    public async Task Resume_WrongAnswers_ChangeNothing()
    {
        await using RunTest test = await RunTest.CreateAsync(DeleteThen("Done."));
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        string run = asked[0].RunId;
        AgentUiState before = await test.StateAsync();
        InteractionResponse good = InteractionSteps.Answer(question.Id, InteractionSteps.Yes);
        using var deep = JsonDocument.Parse(new string('[', 70) + new string(']', 70), new JsonDocumentOptions { MaxDepth = 100 });
        InteractionResponse unknown = InteractionSteps.Answer("i_ffffffffffffffffffffffffffffffff", InteractionSteps.Yes);

        await FailsAsync("PSA4103");
        await FailsAsync("PSA4104", unknown);
        await FailsAsync("PSA4104", good, unknown);
        await FailsAsync("PSA4110", good, good);
        await FailsAsync("PSA4106", InteractionSteps.Answer(question.Id, "\"approved\""));
        await FailsAsync("PSA4106", InteractionSteps.Answer(question.Id, """{"approved":"yes"}"""));
        await FailsAsync("PSA4106", InteractionSteps.Answer(question.Id, """{"approved":true,"editedArgs":{"ops":[]}}"""));
        await FailsAsync("PSA4106", new InteractionResponse(question.Id, InteractionStatus.Resolved));
        await FailsAsync("PSA4110", good with { Payload = deep.RootElement });
        await FailsAsync("PSA4110", good with { Status = (InteractionStatus)9 });
        _ = await TestHost.FailsAsync("PSA4101", () => test.ResumeAsync(TestHost.Bob, run, good));
        _ = await TestHost.FailsAsync("PSA4101", () => test.ResumeAsync("r_ffffffffffffffffffffffffffffffff", good));

        AgentUiState after = await test.StateAsync();
        Assert.AreEqual(before.ToJson(), after.ToJson());
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
        InteractionSteps.AssertCompleted(await test.AnswerAsync(asked, InteractionSteps.Yes));

        async Task FailsAsync(string code, params InteractionResponse[] responses)
        {
            _ = await TestHost.FailsAsync(code, () => test.ResumeAsync(run, responses));
        }
    }

    [TestMethod]
    public async Task Resume_AnswerOfAnotherRun_IsUnknown()
    {
        await using RunTest test = await RunTest.CreateAsync(DeleteThen("Done.").Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("b", InteractionSteps.DeleteSecond))));
        (List<AgentEvent> first, Interaction old) = await test.AskAsync();
        _ = await test.AnswerAsync(first, InteractionSteps.No);
        (List<AgentEvent> second, _) = await test.AskAsync();

        // An answer that was good once opens nothing else, neither in its run nor in another.
        _ = await TestHost.FailsAsync("PSA4104", () => test.ResumeAsync(second[0].RunId, InteractionSteps.Answer(old.Id, InteractionSteps.Yes)));
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Resume_SentTwice_GivesTheSameEventsAndIsAppliedOnce()
    {
        await using RunTest test = await RunTest.CreateAsync(DeleteThen("Done."));
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        List<AgentEvent> events = await test.AnswerAsync(asked, """{"approved":true,"comment":"ok"}""");
        List<AgentEvent> again = await test.ResumeAsync(asked[0].RunId, InteractionSteps.Answer(question.Id, """{ "comment": "ok", "approved": true }"""));
        CollectionAssert.AreEqual(events, again);
        CollectionAssert.AreEqual((string[])["Two"], await test.TitlesAsync());

        // Another answer to the same question is not the same call.
        _ = await TestHost.FailsAsync("PSA4104", () => test.ResumeAsync(asked[0].RunId, InteractionSteps.Answer(question.Id, InteractionSteps.No)));
    }

    [TestMethod]
    public async Task Resume_ManyAtOnce_IsAppliedOnce()
    {
        await using RunTest test = await RunTest.CreateAsync(DeleteThen("Done."));
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        List<AgentEvent>[] all = await Task.WhenAll(
            Enumerable.Range(0, 8).Select(_ => Task.Run(() => test.ResumeAsync(asked[0].RunId, InteractionSteps.Answer(question.Id, InteractionSteps.Yes)))));
        foreach (List<AgentEvent> events in all)
        {
            CollectionAssert.AreEqual(all[0], events);
        }

        InteractionSteps.AssertCompleted(all[0]);
        CollectionAssert.AreEqual((string[])["Two"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Expiry_CancelsTheRunAndLeavesTheDeck()
    {
        await using RunTest test = await RunTest.CreateAsync(DeleteThen("Done."));
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        Task<List<AgentEvent>> follower = RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, asked[0].RunId, asked[^1].Sequence));
        test.Kit.Clock.Advance(TimeSpan.FromMinutes(30) - TimeSpan.FromSeconds(1));
        Assert.AreEqual(RunState.Waiting, (await test.StateAsync()).Run!.State);
        test.Kit.Clock.Advance(TimeSpan.FromSeconds(1));
        List<AgentEvent> end = await follower;
        Assert.AreEqual(InteractionStatus.Cancelled, end.OfType<InteractionResolved>().Single().Status);
        Assert.AreEqual(RunOutcome.Cancelled, ((RunFinished)end[^1]).Outcome);
        _ = await TestHost.FailsAsync("PSA4105", () => test.ResumeAsync(asked[0].RunId, InteractionSteps.Answer(question.Id, InteractionSteps.Yes)));
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task Budget_DoesNotRunWhileThePersonThinks()
    {
        await using RunTest test = await RunTest.CreateAsync(DeleteThen("Done."));
        (List<AgentEvent> asked, _) = await test.AskAsync();
        test.Kit.Clock.Advance(TimeSpan.FromMinutes(29));
        List<AgentEvent> events = await test.AnswerAsync(asked, InteractionSteps.Yes);
        InteractionSteps.AssertCompleted(events);
        Assert.IsLessThan(60_000, ((RunFinished)events[^1]).Usage.DurationMs!.Value);
    }

    [TestMethod]
    public async Task Cancel_WhileItWaits_ClosesTheQuestion()
    {
        await using RunTest test = await RunTest.CreateAsync(DeleteThen("Done."));
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        await test.Host.CancelRunAsync(TestHost.Ann, asked[0].RunId).AsTask().WaitAsync(RunTest.Patience);
        AgentUiState state = await test.StateAsync();
        Assert.AreEqual(RunState.Cancelled, state.Run!.State);
        Assert.IsEmpty(state.Interactions);
        _ = await TestHost.FailsAsync("PSA4104", () => test.ResumeAsync(asked[0].RunId, InteractionSteps.Answer(question.Id, InteractionSteps.Yes)));
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
        Assert.Contains("notExecuted", (await test.MessagesAsync()).OfType<ToolResultMessage>().Single().Result);
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task Message_ThatSaysApproved_IsNoAnswer()
    {
        await using RunTest test = await RunTest.CreateAsync(DeleteThen("Done."));
        (List<AgentEvent> asked, _) = await test.AskAsync();
        _ = await TestHost.FailsAsync("PSA4103", () => test.RunAsync("approved"));
        Assert.AreEqual(RunState.Waiting, (await test.StateAsync()).Run!.State);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
        Assert.HasCount(2, await test.MessagesAsync());
        InteractionSteps.AssertCompleted(await test.AnswerAsync(asked, InteractionSteps.Yes));
    }

    [TestMethod]
    public async Task Resume_ReaderGoesAway_CancelsTheRunUnlessAnotherReads()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", InteractionSteps.DeleteFirst)))
            .Turn(turn => turn.WaitForCancellation()));
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        var request = new ResumeRequest(TestHost.Ann, asked[0].RunId, [InteractionSteps.Answer(question.Id, InteractionSteps.Yes)]);
        IAsyncEnumerator<AgentEvent> first = test.Host.ResumeRunAsync(request).GetAsyncEnumerator();
        IAsyncEnumerator<AgentEvent> second = test.Host.ResumeRunAsync(request).GetAsyncEnumerator();
        Assert.IsTrue(await first.MoveNextAsync().AsTask().WaitAsync(RunTest.Patience));
        Assert.IsTrue(await second.MoveNextAsync().AsTask().WaitAsync(RunTest.Patience));
        AgentRun run = test.Host.Runs.Find(TestHost.Ann, asked[0].RunId);
        await first.DisposeAsync();
        Assert.AreEqual(RunStop.None, run.Cancellation.Reason);
        await second.DisposeAsync();
        await run.End.WaitAsync(RunTest.Patience);
        Assert.AreEqual(RunState.Cancelled, run.State);
    }

    [TestMethod]
    public async Task Ask_StoreFails_EndsTheRunAsFailed()
    {
        var store = new SwitchableWorkspaceStore();
        await using var kit = new AgentTestHost(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "New"))))
                .Turn(turn => turn.Expect(_ => { store.RefusesUpdates = true; }).RespondWithFunctionCalls(RunTest.Apply("b", InteractionSteps.DeleteFirst))),
            options => options with { WorkspaceStore = store });
        RunTest test = await RunTest.CreateAsync(kit);
        _ = RunTest.AssertFailed(await test.RunAsync(), "PSA4114");
        store.RefusesUpdates = false;
        CollectionAssert.AreEqual((string[])["New", "Two"], await test.TitlesAsync());
        Assert.IsEmpty((await test.StateAsync()).Interactions);
    }

    [TestMethod]
    public async Task Dispose_WhileItWaits_EndsTheRun()
    {
        RunTest test = await RunTest.CreateAsync(DeleteThen("Done."));
        _ = await test.AskAsync();
        await test.DisposeAsync();
    }

    private static ChatScript DeleteThen(string text)
    {
        return new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", InteractionSteps.DeleteFirst))).Respond(text);
    }
}
