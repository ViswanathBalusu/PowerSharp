// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Testing;

namespace PowerSharp.Ai.TestKit.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AIS-005")]
public sealed class FunctionCallScriptTests
{
    private static readonly ChatMessage[] s_user = [new ChatMessage(ChatRole.User, "make a deck")];

    private static ChatOptions Offer(params AITool[] tools)
    {
        return new ChatOptions { Tools = [.. tools] };
    }

    private static AIFunction Echo(string name, string reply)
    {
        return AIFunctionFactory.Create((string? title) => reply + ":" + title, name);
    }

    private static Dictionary<string, object?> Args(string title)
    {
        return new Dictionary<string, object?> { ["title"] = title };
    }

    // ------------------------------------------------------------------ the happy path

    [TestMethod]
    public async Task RunAsync_OneToolRound_ServesTheCallAndReturnsTheFinalAnswer()
    {
        ScriptedChatClient client = new FunctionCallScript()
            .ExpectFirstRequest(turn => turn.ExpectMessage(^1, ChatRole.User, "make a deck").ExpectToolsInclude("add_slide"))
            .Call("add_slide", Args("Intro"))
            .ExpectResultText("add_slide", "slide-1:Intro")
            .Finish("Added the slide.")
            .CreateClient();

        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(client, s_user, Offer(Echo("add_slide", "slide-1")));

        Assert.AreEqual("Added the slide.", result.Text);
        Assert.AreEqual(2, result.RequestCount);
        ToolInvocation invocation = result.Invocations.Single();
        Assert.AreEqual("call_1", invocation.CallId);
        Assert.AreEqual("add_slide", invocation.Name);
        Assert.IsTrue(invocation.Succeeded);
        Assert.AreEqual("slide-1:Intro", invocation.ResultText);
        client.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task RunAsync_TwoRounds_SendsTheHistoryAndTheResultsEveryTime()
    {
        ScriptedChatClient client = new FunctionCallScript()
            .Call("add_slide", Args("Intro"))
            .Call("set_title", Args("Welcome"))
            .ExpectResultContains("set_title", "title-set")
            .Finish("Done.")
            .CreateClient();

        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(client, s_user, Offer(Echo("add_slide", "slide-1"), Echo("set_title", "title-set")));

        Assert.AreEqual(3, result.RequestCount);
        Assert.AreEqual("call_1,call_2", string.Join(",", result.Invocations.Select(static invocation => invocation.CallId)));
        ChatRole[] roles = [.. result.Messages.Select(static message => message.Role)];
        Assert.AreEqual("user,assistant,tool,assistant,tool,assistant", string.Join(",", roles.Select(static role => role.Value)));
        Assert.HasCount(1, client.Requests[2].Messages.SelectMany(static message => message.Contents).OfType<FunctionResultContent>().Where(static r => r.CallId == "call_2"));
        client.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task RunAsync_ParallelCalls_RunInOrderWithDistinctIds()
    {
        ScriptedChatClient client = new FunctionCallScript()
            .CallAll(("add_slide", Args("A")), ("add_slide", Args("B")))
            .ExpectResultText("call_1_1", "s:A")
            .ExpectResultText("call_1_2", "s:B")
            .Finish("Two slides.")
            .CreateClient();

        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(client, s_user, Offer(Echo("add_slide", "s")));

        Assert.AreEqual("call_1_1,call_1_2", string.Join(",", result.Invocations.Select(static invocation => invocation.CallId)));
        Assert.HasCount(2, result.Messages[2].Contents.OfType<FunctionResultContent>());
        client.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task RunAsync_ExplicitCallId_IsUsedOnBothSides()
    {
        ScriptedChatClient client = new FunctionCallScript()
            .Call("add_slide", Args("A"), callId: "my-id")
            .ExpectResultText("my-id", "s:A")
            .Finish("ok")
            .CreateClient();

        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(client, s_user, Offer(Echo("add_slide", "s")));

        Assert.AreEqual("my-id", result.Invocations.Single().CallId);
    }

    [TestMethod]
    public async Task RunAsync_Streaming_UsesTheStreamingCalls()
    {
        ScriptedChatClient client = new FunctionCallScript()
            .ExpectEveryRequest(turn => turn.ExpectStreaming())
            .Call("add_slide", Args("A"))
            .Finish("streamed")
            .CreateClient();

        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(client, s_user, Offer(Echo("add_slide", "s")), streaming: true);

        Assert.AreEqual("streamed", result.Text);
        Assert.IsTrue(client.Requests.All(static request => request.IsStreaming));
    }

    [TestMethod]
    public async Task RunAsync_FinishWithConfiguredTurn_AssertsOnTheLastRequest()
    {
        ScriptedChatClient client = new FunctionCallScript()
            .Call("add_slide", Args("A"))
            .Finish(turn => turn.ExpectMessageCount(3).Respond("fine"))
            .CreateClient();

        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(client, s_user, Offer(Echo("add_slide", "s")));

        Assert.AreEqual("fine", result.Text);
    }

    [TestMethod]
    public async Task GetResponseAsync_WithoutALoop_OffersTheToolCallAsAFunctionCallContent()
    {
        ScriptedChatClient client = new FunctionCallScript().Call("add_slide", Args("A")).Finish("x").CreateClient();

        ChatResponse response = await client.GetResponseAsync(s_user);

        FunctionCallContent call = response.Messages.Single().Contents.OfType<FunctionCallContent>().Single();
        Assert.AreEqual("call_1", call.CallId);
        Assert.AreEqual("A", call.Arguments!["title"]);
        Assert.AreEqual(ChatFinishReason.ToolCalls, response.FinishReason);
    }

    // ------------------------------------------------------------------ result assertions

    [TestMethod]
    public async Task RunAsync_ResultDiffers_FailsWithTheCallAndBothTexts()
    {
        ScriptedChatClient client = new FunctionCallScript()
            .Call("add_slide", Args("A"))
            .ExpectResultText("add_slide", "something else")
            .Finish("x")
            .CreateClient();

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => FunctionCallLoop.RunAsync(client, s_user, Offer(Echo("add_slide", "s"))));

        Assert.Contains("turn 2 of 2", exception.Message);
        Assert.Contains("result of add_slide(call_1)", exception.Message);
        Assert.Contains("expected the result text \"something else\" but it is \"s:A\"", exception.Message);
    }

    [TestMethod]
    public async Task RunAsync_CustomAssertion_ReceivesTheResultContent()
    {
        FunctionResultContent? seen = null;
        ScriptedChatClient client = new FunctionCallScript()
            .Call("add_slide", Args("A"))
            .ExpectResult("add_slide", result => seen = result)
            .Finish("x")
            .CreateClient();

        await FunctionCallLoop.RunAsync(client, s_user, Offer(Echo("add_slide", "s")));

        Assert.AreEqual("call_1", seen!.CallId);
    }

    [TestMethod]
    public async Task RunAsync_ToolThrows_TheModelSeesAnErrorResultAndCanContinue()
    {
        AIFunction broken = AIFunctionFactory.Create(
            new Func<string>(static () => throw new InvalidOperationException("no space left")),
            "add_slide");
        ScriptedChatClient client = new FunctionCallScript()
            .Call("add_slide")
            .ExpectError("add_slide")
            .ExpectResultText("add_slide", "Error: Function failed.")
            .Finish("I could not add the slide.")
            .CreateClient();

        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(client, s_user, Offer(broken));

        ToolInvocation invocation = result.Invocations.Single();
        Assert.IsFalse(invocation.Succeeded);
        Assert.IsTrue(invocation.WasKnown);
        Assert.AreEqual("no space left", invocation.Exception!.Message);
        Assert.AreEqual("I could not add the slide.", result.Text);
    }

    [TestMethod]
    public async Task RunAsync_UnknownTool_AnswersWithAnErrorResult()
    {
        ScriptedChatClient client = new FunctionCallScript()
            .Call("delete_everything")
            .ExpectResultContains("delete_everything", "not found")
            .Finish("ok")
            .CreateClient();

        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(client, s_user, Offer(Echo("add_slide", "s")));

        ToolInvocation invocation = result.Invocations.Single();
        Assert.IsFalse(invocation.WasKnown);
        Assert.IsFalse(invocation.Succeeded);
        Assert.Contains("delete_everything", (string)invocation.Result!);
    }

    [TestMethod]
    public async Task RunAsync_ExpectErrorOnSuccessfulCall_Fails()
    {
        ScriptedChatClient client = new FunctionCallScript()
            .Call("add_slide", Args("A"))
            .ExpectError("add_slide")
            .Finish("x")
            .CreateClient();

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => FunctionCallLoop.RunAsync(client, s_user, Offer(Echo("add_slide", "s"))));

        Assert.Contains("expected an error result", exception.Message);
    }

    [TestMethod]
    public async Task GetResponseAsync_ResultMissingFromTheNextRequest_Fails()
    {
        ScriptedChatClient client = new FunctionCallScript().Call("add_slide", Args("A")).Finish("x").CreateClient();
        await client.GetResponseAsync(s_user);

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => client.GetResponseAsync(s_user));

        Assert.Contains("expected exactly one result for the call add_slide(call_1) but the request has 0", exception.Message);
        Assert.Contains("the history does not contain the call add_slide(call_1)", exception.Message);
    }

    [TestMethod]
    public async Task GetResponseAsync_ResultForAnUnknownCall_Fails()
    {
        ScriptedChatClient client = new FunctionCallScript().Call("add_slide", Args("A")).Finish("x").CreateClient();
        await client.GetResponseAsync(s_user);
        ChatMessage[] history =
        [
            .. s_user,
            new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("call_1", "add_slide")]),
            new ChatMessage(ChatRole.Tool, [new FunctionResultContent("call_1", "ok"), new FunctionResultContent("call_9", "stray")]),
        ];

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => client.GetResponseAsync(history));

        Assert.Contains("results for calls that were never emitted: [call_9]", exception.Message);
    }

    // ------------------------------------------------------------------ the loop

    [TestMethod]
    public async Task RunAsync_ModelNeverStopsCalling_FailsAfterTheLimit()
    {
        ScriptedChatClient client = new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCall("add_slide"))
            .Turn(turn => turn.RespondWithFunctionCall("add_slide"))
            .Turn(turn => turn.RespondWithFunctionCall("add_slide"))
            .CreateClient();

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => FunctionCallLoop.RunAsync(client, s_user, Offer(Echo("add_slide", "s")), maxRequests: 2));

        Assert.Contains("after 2 request(s)", exception.Message);
        Assert.AreEqual(2, client.ConsumedTurnCount);
    }

    [TestMethod]
    public async Task RunAsync_NoToolCalls_ReturnsTheFirstResponse()
    {
        ScriptedChatClient client = new ChatScript().Respond("just text").CreateClient();

        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(client, s_user);

        Assert.AreEqual("just text", result.Text);
        Assert.AreEqual(1, result.RequestCount);
        Assert.IsEmpty(result.Invocations);
    }

    [TestMethod]
    public async Task RunAsync_InformationalFunctionCall_IsNotInvoked()
    {
        ScriptedChatClient client = new ChatScript()
            .Turn(turn => turn.RespondWithContents(new FunctionCallContent("c1", "add_slide") { InformationalOnly = true }, new TextContent("already done")))
            .CreateClient();

        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(client, s_user, Offer(Echo("add_slide", "s")));

        Assert.IsEmpty(result.Invocations);
        Assert.AreEqual("already done", result.Text);
    }

    [TestMethod]
    public async Task RunAsync_CancelledToken_PropagatesFromTheTool()
    {
        using var cancellation = new CancellationTokenSource();
        AIFunction slow = AIFunctionFactory.Create(
            (CancellationToken token) =>
            {
                cancellation.Cancel();
                token.ThrowIfCancellationRequested();
                return "never";
            },
            "slow");
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.RespondWithFunctionCall("slow")).Respond("unreachable").CreateClient();

        await Assert.ThrowsAsync<OperationCanceledException>(() => FunctionCallLoop.RunAsync(client, s_user, Offer(slow), cancellationToken: cancellation.Token));
    }

    [TestMethod]
    public async Task RunAsync_ZeroRequestsAllowed_Throws()
    {
        ScriptedChatClient client = new ChatScript().Respond("x").CreateClient();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => FunctionCallLoop.RunAsync(client, s_user, maxRequests: 0));
    }

    // ------------------------------------------------------------------ building the script

    [TestMethod]
    public void ToScript_WithoutFinish_Throws()
    {
        FunctionCallScript script = new FunctionCallScript().Call("add_slide");

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => script.ToScript());

        Assert.Contains("Finish", exception.Message);
    }

    [TestMethod]
    public void ExpectResult_BeforeAnyCall_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => new FunctionCallScript().ExpectResultText("add_slide", "x"));
    }

    [TestMethod]
    public void ExpectResult_UnknownCall_NamesTheCallsOfTheRound()
    {
        FunctionCallScript script = new FunctionCallScript().Call("add_slide");

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => script.ExpectResultText("other", "x"));

        Assert.Contains("add_slide(call_1)", exception.Message);
    }

    [TestMethod]
    public void ExpectResult_AmbiguousName_AsksForACallId()
    {
        FunctionCallScript script = new FunctionCallScript().CallAll(("add_slide", null), ("add_slide", null));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => script.ExpectResultText("add_slide", "x"));

        Assert.Contains("use a call ID", exception.Message);
    }

    [TestMethod]
    public void Call_AfterFinish_Throws()
    {
        FunctionCallScript script = new FunctionCallScript().Finish("done");

        Assert.Throws<InvalidOperationException>(() => script.Call("add_slide"));
    }

    [TestMethod]
    public void ToScript_TwoRounds_HasOneTurnPerRoundPlusTheFinalTurn()
    {
        ChatScript script = new FunctionCallScript().Call("a").Call("b").Finish("x").ToScript();

        Assert.AreEqual(3, script.Count);
        Assert.AreEqual("tool calls of round 1", script.Turns[0].Name);
        Assert.AreEqual("final answer", script.Turns[2].Name);
    }

    [TestMethod]
    public void ResultText_Variants_ReadAsText()
    {
        Assert.AreEqual(string.Empty, FunctionCallScript.ResultText(new FunctionResultContent("c", null)));
        Assert.AreEqual("text", FunctionCallScript.ResultText(new FunctionResultContent("c", "text")));
        Assert.AreEqual("42", FunctionCallScript.ResultText(new FunctionResultContent("c", 42)));
        Assert.AreEqual("json", FunctionCallScript.ResultText(new FunctionResultContent("c", System.Text.Json.JsonElement.Parse("\"json\""))));
        Assert.AreEqual("{\"a\":1}", FunctionCallScript.ResultText(new FunctionResultContent("c", System.Text.Json.JsonElement.Parse("{\"a\":1}"))));
    }
}
