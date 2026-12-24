// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agents.Tests.Runs;

namespace PowerSharp.Agents.Tests.Interactions;

/// <summary>What the tests do with a run that asks a person.</summary>
internal static class InteractionSteps
{
    internal const string Yes = """{"approved":true}""";
    internal const string No = """{"approved":false}""";
    internal const string DeleteFirst = """{"op":"deleteSlide","slides":["slide:256"]}""";
    internal const string DeleteSecond = """{"op":"deleteSlide","slides":["slide:257"]}""";

    /// <summary>Runs until the run waits, and checks that everybody can see that it does.</summary>
    internal static async Task<(List<AgentEvent> Events, Interaction Question)> AskAsync(this RunTest test, ChangeChannel channel = ChangeChannel.Api)
    {
        List<AgentEvent> events = await test.RunAsync(channel: channel);
        Interaction question = GetQuestion(events);
        AgentUiState state = await test.StateAsync();
        Assert.AreEqual(RunState.Waiting, state.Run!.State);
        Assert.AreEqual(question.Id, state.Interactions.Single().Id);
        return (events, question);
    }

    /// <summary>Gets the question of a segment that ends with one.</summary>
    internal static Interaction GetQuestion(List<AgentEvent> events)
    {
        RunFinished finished = Assert.IsInstanceOfType<RunFinished>(events[^1], events[^1].ToString());
        Assert.AreEqual(RunOutcome.Waiting, finished.Outcome, string.Join("; ", events.OfType<ToolCallResult>().Select(result => result.Result)));
        Assert.IsInstanceOfType<InteractionRequested>(events[^2]);
        Assert.AreSame(((InteractionRequested)events[^2]).Interaction, finished.Interactions.Single());
        return finished.Interactions[0];
    }

    /// <summary>Makes an answer. Without a payload the person cancels.</summary>
    internal static InteractionResponse Answer(string interactionId, string? payload)
    {
        return payload is null
            ? new InteractionResponse(interactionId, InteractionStatus.Cancelled)
            : new InteractionResponse(interactionId, InteractionStatus.Resolved, JsonElement.Parse(payload));
    }

    internal static Task<List<AgentEvent>> ResumeAsync(this RunTest test, string runId, params InteractionResponse[] responses)
    {
        return test.ResumeAsync(TestHost.Ann, runId, responses);
    }

    internal static Task<List<AgentEvent>> ResumeAsync(this RunTest test, Principal principal, string runId, params InteractionResponse[] responses)
    {
        return RunTest.ReadAsync(test.Host.ResumeRunAsync(new ResumeRequest(principal, runId, responses)));
    }

    /// <summary>Answers a question, and checks how the next segment begins.</summary>
    internal static async Task<List<AgentEvent>> AnswerAsync(this RunTest test, List<AgentEvent> asked, string? payload)
    {
        Interaction question = GetQuestion(asked);
        List<AgentEvent> events = await test.ResumeAsync(asked[0].RunId, Answer(question.Id, payload));
        Assert.IsTrue(Assert.IsInstanceOfType<RunStarted>(events[0]).IsResumed);
        Assert.IsInstanceOfType<StateSnapshot>(events[1]);
        Assert.AreEqual(question.Id, Assert.IsInstanceOfType<InteractionResolved>(events[2]).InteractionId);
        for (int i = 0; i < events.Count; i++)
        {
            Assert.AreEqual(asked[^1].Sequence + 1 + i, events[i].Sequence);
            Assert.AreEqual(asked[0].RunId, events[i].RunId);
            Assert.AreEqual(i == events.Count - 1, events[i].IsLast);
        }

        return events;
    }

    internal static ToolCallResult ResultOf(this List<AgentEvent> events, string callId)
    {
        return events.OfType<ToolCallResult>().Single(result => result.ToolCallId == callId);
    }

    internal static void AssertCompleted(List<AgentEvent> events)
    {
        Assert.AreEqual(RunOutcome.Completed, Assert.IsInstanceOfType<RunFinished>(events[^1], events[^1].ToString()).Outcome);
    }
}
