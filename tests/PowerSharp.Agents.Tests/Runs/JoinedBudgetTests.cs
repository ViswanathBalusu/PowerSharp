// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

/// <summary>A run and its features draw from one budget (T41.14.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-106")]
[Requirement("FR-AGT-097")]
public sealed class JoinedBudgetTests
{
    [TestMethod]
    public async Task Calls_OfAFeature_CountOnce_InTheUsageOfTheRun()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript()
            .Turn(static turn => turn.Respond(Answer(RunTest.Call("a", "generate_notes"), 100, 10)))
            .Turn(static turn => turn.Respond(Answer(new TextContent("""{"notes":"One."}"""), 20, 3)))
            .Turn(static turn => turn.Respond(Answer(new TextContent("""{"notes":"Two."}"""), 30, 4)))
            .Turn(static turn => turn.Respond(Answer(new TextContent("Done."), 200, 5))));

        List<AgentEvent> events = await test.RunAsync();

        RunTest.AssertCompleted(events);
        RunUsage usage = ((RunFinished)events[^1]).Usage;
        Assert.AreEqual((4, 350L, 22L), (usage.ModelCalls, usage.InputTokens, usage.OutputTokens));
        RunUsage shown = (await test.StateAsync()).Run!.Usage;
        Assert.AreEqual((usage.ModelCalls, usage.InputTokens, usage.OutputTokens), (shown.ModelCalls, shown.InputTokens, shown.OutputTokens));
    }

    [TestMethod]
    public async Task Limit_ReachedInsideAFeature_EndsTheRun()
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript().Turn(static turn => turn.RespondWithFunctionCalls(RunTest.Call("a", "generate_notes"))).Respond("""{"notes":"One."}""").Respond("""{"notes":"Never."}"""),
            static options => options with { Budget = options.Budget with { MaxModelCalls = 2 } }));

        List<AgentEvent> events = await test.RunAsync();

        RunFailed failed = Assert.IsInstanceOfType<RunFailed>(events[^1], events[^1].ToString());
        Assert.AreEqual("PSA4108", failed.Code);
        Assert.AreEqual(2, test.Model.Requests.Count);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task Tokens_OfAFeature_CountTowardsTheLimitOfTheRun()
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript()
                .Turn(static turn => turn.Respond(Answer(RunTest.Call("a", "generate_notes"), 10, 1)))
                .Turn(static turn => turn.Respond(Answer(new TextContent("""{"notes":"One."}"""), 5_000_000, 1)))
                .Respond("""{"notes":"Two."}""").Respond("Never."),
            static options => options with { Budget = options.Budget with { MaxInputTokens = 1_000_000 } }));

        List<AgentEvent> events = await test.RunAsync();

        Assert.AreEqual("PSA4108", Assert.IsInstanceOfType<RunFailed>(events[^1], events[^1].ToString()).Code);

        // The calls for the other slides may be on their way already, but the agent gets no answer.
        Assert.IsLessThanOrEqualTo(3, test.Model.Requests.Count);
        Assert.IsEmpty((await test.StateAsync()).Run!.Versions);
    }

    private static ChatResponse Answer(AIContent content, long input, long output)
    {
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, [content])) { Usage = new UsageDetails { InputTokenCount = input, OutputTokenCount = output } };
    }
}
