// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-217")]
public sealed class ReasoningTests
{
    private const string Secret = "The deck says";

    [TestMethod]
    public async Task Reasoning_ByDefault_IsNotInTheStreamNorInTheThread()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(Script());
        AgUiStream stream = await test.StreamAsync(test.Input("What is it about?"));
        Assert.AreEqual("success", stream.Outcome);
        Assert.DoesNotContain(Secret, stream.Text);
        Assert.IsFalse(stream.Types.Any(type => type.StartsWith("REASONING", StringComparison.Ordinal)), stream.Text);
        await AssertNotStoredAsync(test);
    }

    [TestMethod]
    public async Task Reasoning_WhenTheHostAllowsIt_ComesAsItsOwnEventsAndIsNotStored()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(Script(), options => options with { Reasoning = ReasoningPolicy.Forwarded });
        AgUiStream stream = await test.StreamAsync(test.Input("What is it about?"));
        Assert.AreEqual("success", stream.Outcome);
        string[] order = [.. stream.Types.Where(type => type.StartsWith("REASONING", StringComparison.Ordinal) || type is "TEXT_MESSAGE_START" or "TOOL_CALL_START")];
        CollectionAssert.AreEqual(
            (string[])
            [
                "REASONING_START", "REASONING_MESSAGE_START", "REASONING_MESSAGE_CONTENT", "REASONING_MESSAGE_CONTENT", "REASONING_MESSAGE_END", "REASONING_END", "TOOL_CALL_START",
                "REASONING_START", "REASONING_MESSAGE_START", "REASONING_MESSAGE_CONTENT", "REASONING_MESSAGE_END", "REASONING_END", "TEXT_MESSAGE_START",
            ],
            order,
            stream.Text);
        string all = string.Concat(stream.Of("REASONING_MESSAGE_CONTENT").Select(item => item.GetProperty("delta").GetString()));
        Assert.AreEqual(Secret + " it is \U0001F600 a plan.Now I know.", all, "A letter that the service cut in two is whole again.");
        Assert.DoesNotContain("encrypted-by-the-service", stream.Text, "What a service has encrypted is only for it.");
        Assert.IsEmpty(
            stream.Of("REASONING_START").Select(Id).Intersect(stream.Of("TEXT_MESSAGE_START").Select(Id)), "A piece of reasoning is no message of the thread.");
        await AssertNotStoredAsync(test);

        static string? Id(JsonElement item)
        {
            return item.GetProperty("messageId").GetString();
        }
    }

    [TestMethod]
    public async Task Reasoning_OfAnEarlierRun_IsNotGivenToAModelAgain()
    {
        foreach (ReasoningPolicy policy in Enum.GetValues<ReasoningPolicy>())
        {
            await using AgUiTest test = await AgUiTest.CreateAsync(
                Script().Turn(turn => turn.Expect(request =>
                {
                    Assert.IsFalse(request.Messages.SelectMany(message => message.Contents).Any(content => content is TextReasoningContent), policy.ToString());
                    Assert.IsFalse(request.Messages.Any(message => message.Text.Contains(Secret, StringComparison.Ordinal)), policy.ToString());
                }).Respond("Again.")),
                options => options with { Reasoning = policy });
            _ = await test.StreamAsync(test.Input("What is it about?"));

            // Also when a client sends it back as the messages of the protocol, which has a role for it.
            JsonArray history = await test.HistoryAsync();
            history.Add(new JsonObject { ["id"] = "thought-1", ["role"] = "reasoning", ["content"] = Secret + " do more." });
            AgUiStream second = await test.StreamAsync(test.Input("And now?", "client-run-2", history, "message-2"));
            Assert.AreEqual("success", second.Outcome, second.Text);
            test.Kit.Client.VerifyAllConsumed();
            Assert.IsEmpty(test.Kit.Failures);
        }
    }

    [TestMethod]
    public async Task Reasoning_ThatEndsWithTheRun_IsClosed()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(
            new ChatScript().Turn(turn => turn.Stream(Think("Nothing else comes."))), options => options with { Reasoning = ReasoningPolicy.Forwarded });
        AgUiStream stream = await test.StreamAsync(test.Input("Hi"));
        _ = Assert.ContainsSingle(stream.Of("REASONING_END"));
    }

    private static ChatScript Script()
    {
        return new ChatScript()
            .Turn(turn => turn.Stream(
                Think(Secret + " it is \uD83D"),
                new ChatResponseUpdate(ChatRole.Assistant, [new TextReasoningContent("\uDE00 a plan.") { ProtectedData = "encrypted-by-the-service" }]),
                new ChatResponseUpdate(ChatRole.Assistant, [AgUiTest.Call("a", "describe_presentation")])))
            .Turn(turn => turn.Stream(Think("Now I know."), new ChatResponseUpdate(ChatRole.Assistant, "It is a plan.")));
    }

    private static ChatResponseUpdate Think(string text)
    {
        return new ChatResponseUpdate(ChatRole.Assistant, [new TextReasoningContent(text)]);
    }

    private static async Task AssertNotStoredAsync(AgUiTest test)
    {
        string stored = (await test.HistoryAsync()).ToJsonString();
        Assert.Contains("It is a plan.", stored);
        Assert.DoesNotContain(Secret, stored);
        Assert.DoesNotContain("Now I know", stored);
    }
}
