// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Interactions;

/// <summary>What stays of a question to a person.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-141")]
public sealed class InteractionRecorderTests
{
    [TestMethod]
    [DataRow("""{"approved":true}""", InteractionStatus.Resolved)]
    [DataRow("""{"approved":false,"comment":"Keep it."}""", InteractionStatus.Resolved)]
    [DataRow(null, InteractionStatus.Cancelled)]
    public async Task Answered_IsInTheThreadBeforeTheResult(string? payload, InteractionStatus status)
    {
        await using RunTest test = await RunTest.CreateAsync(Script());
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        test.Kit.Clock.Advance(TimeSpan.FromMinutes(2));
        InteractionSteps.AssertCompleted(await test.AnswerAsync(asked, payload));
        ThreadMessage[] messages = [.. await test.MessagesAsync()];
        InteractionMessage record = messages.OfType<InteractionMessage>().Single();
        Assert.AreEqual(question.Id, record.InteractionId);
        Assert.AreEqual(status, record.Status);
        Assert.AreEqual(payload, record.Response);
        Assert.AreEqual(TestHost.Ann.Id, record.AnsweredBy);
        Assert.AreEqual("a", record.ToolCallId);
        Assert.IsFalse(record.IsExpired);
        Assert.AreEqual(test.Kit.Clock.GetUtcNow(), record.CreatedAt);
        int index = Array.IndexOf(messages, record);
        Assert.AreEqual("a", ((ToolResultMessage)messages[index + 1]).ToolCallId);
        Assert.AreEqual(messages.Length, messages.Select(message => message.Id).Distinct().Count());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Unanswered_IsInTheThread(bool isExpired)
    {
        await using RunTest test = await RunTest.CreateAsync(Script());
        (List<AgentEvent> asked, _) = await test.AskAsync();
        AgentRun run = test.Host.Runs.Find(TestHost.Ann, asked[0].RunId);
        if (isExpired)
        {
            test.Kit.Clock.Advance(TimeSpan.FromMinutes(31));
        }
        else
        {
            run.Cancellation.Stop(RunStop.Cancelled);
        }

        await run.End.WaitAsync(RunTest.Patience);
        InteractionMessage record = (await test.MessagesAsync()).OfType<InteractionMessage>().Single();
        Assert.AreEqual(InteractionStatus.Cancelled, record.Status);
        Assert.AreEqual(isExpired, record.IsExpired);
        Assert.IsNull(record.AnsweredBy);
        Assert.IsNull(record.Response);
    }

    [TestMethod]
    public async Task ApprovedChange_NamesTheQuestionInTheLog()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", InteractionSteps.DeleteFirst)))
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("b", RunTest.SetTitle("slide:257", "New"))))
            .Respond("Done."));
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        InteractionSteps.AssertCompleted(await test.AnswerAsync(asked, InteractionSteps.Yes));
        IReadOnlyList<OperationLogEntry> log = await test.Host.LogAsync(TestHost.Ann, test.Workspace);
        string?[] actors = [.. log.Select(entry => entry.Actor)];
        Assert.HasCount(2, actors);
        Assert.Contains("deleteSlide", log[0].OperationsJson);
        Assert.AreEqual("agent:api:" + asked[0].RunId + ":" + question.Id, actors[^2]);
        Assert.AreEqual("agent:api:" + asked[0].RunId, actors[^1], "A change that nobody was asked about names no question.");
        Assert.AreEqual(question.Id, OriginScope.Parse(actors[^2]).InteractionId);
        Assert.AreEqual(asked[0].RunId, OriginScope.Parse(actors[^2]).RunId);
    }

    [TestMethod]
    public async Task DeclinedChange_IsNotInTheLog()
    {
        await using RunTest test = await RunTest.CreateAsync(Script());
        (List<AgentEvent> asked, _) = await test.AskAsync();
        InteractionSteps.AssertCompleted(await test.AnswerAsync(asked, InteractionSteps.No));
        Assert.IsEmpty(await test.Host.LogAsync(TestHost.Ann, test.Workspace));
    }

    private static ChatScript Script()
    {
        return new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", InteractionSteps.DeleteFirst))).Respond("Done.");
    }
}
