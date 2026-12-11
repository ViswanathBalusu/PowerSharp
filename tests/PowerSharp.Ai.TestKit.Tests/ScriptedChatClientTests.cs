// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Testing;

namespace PowerSharp.Ai.TestKit.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AIS-001")]
[Requirement("TR-AIS-005")]
public sealed class ScriptedChatClientTests
{
    private static readonly ChatMessage[] s_userHello = [new ChatMessage(ChatRole.User, "hello")];

    private static async Task<List<ChatResponseUpdate>> ReadAllAsync(IAsyncEnumerable<ChatResponseUpdate> stream)
    {
        var updates = new List<ChatResponseUpdate>();
        await foreach (ChatResponseUpdate update in stream)
        {
            updates.Add(update);
        }

        return updates;
    }

    private static AIFunction Tool(string name)
    {
        return AIFunctionFactory.Create(() => name, name);
    }

    // ------------------------------------------------------------------ replay

    [TestMethod]
    public async Task GetResponseAsync_TwoTurns_RepliesTurnByTurn()
    {
        ScriptedChatClient client = new ChatScript().Respond("first").Respond("second").CreateClient();

        ChatResponse first = await client.GetResponseAsync(s_userHello);
        ChatResponse second = await client.GetResponseAsync(s_userHello);

        Assert.AreEqual("first", first.Text);
        Assert.AreEqual("second", second.Text);
        Assert.AreEqual(ChatRole.Assistant, first.Messages[0].Role);
        Assert.AreEqual(ChatFinishReason.Stop, first.FinishReason);
        Assert.AreEqual(2, client.ConsumedTurnCount);
        Assert.AreEqual(0, client.RemainingTurnCount);
        client.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task GetStreamingResponseAsync_TextChunks_YieldsTheChunksInOrder()
    {
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.StreamText("Hel", "lo ", "world")).CreateClient();

        List<ChatResponseUpdate> updates = await ReadAllAsync(client.GetStreamingResponseAsync(s_userHello));

        Assert.AreEqual("Hel|lo |world", string.Join("|", updates.Select(static update => update.Text)));
        Assert.AreEqual("Hello world", updates.ToChatResponse().Text);
        Assert.AreEqual(ChatFinishReason.Stop, updates[^1].FinishReason);
    }

    [TestMethod]
    public async Task GetStreamingResponseAsync_TurnWithOnlyAResponse_SplitsTheResponseIntoUpdates()
    {
        ScriptedChatClient client = new ChatScript().Respond("whole reply").CreateClient();

        List<ChatResponseUpdate> updates = await ReadAllAsync(client.GetStreamingResponseAsync(s_userHello));

        Assert.AreEqual("whole reply", updates.ToChatResponse().Text);
    }

    [TestMethod]
    public async Task GetResponseAsync_TurnWithOnlyChunks_JoinsTheChunks()
    {
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.StreamText("a", "b", "c")).CreateClient();

        ChatResponse response = await client.GetResponseAsync(s_userHello);

        Assert.AreEqual("abc", response.Text);
        Assert.HasCount(1, response.Messages);
    }

    [TestMethod]
    public async Task GetResponseAsync_ResponseFactory_ReceivesTheRequest()
    {
        ScriptedChatClient client = new ChatScript()
            .Turn(turn => turn.Respond(request => new ChatResponse(new ChatMessage(ChatRole.Assistant, "echo " + request.Messages[^1].Text))))
            .CreateClient();

        ChatResponse response = await client.GetResponseAsync(s_userHello);

        Assert.AreEqual("echo hello", response.Text);
    }

    [TestMethod]
    public async Task GetResponseAsync_FunctionCallTurn_ReturnsAToolCallWithADeterministicId()
    {
        var arguments = new Dictionary<string, object?> { ["title"] = "Intro" };
        ScriptedChatClient client = new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCall("add_slide", arguments))
            .CreateClient();

        ChatResponse response = await client.GetResponseAsync(s_userHello);

        FunctionCallContent call = response.Messages[0].Contents.OfType<FunctionCallContent>().Single();
        Assert.AreEqual("add_slide", call.Name);
        Assert.AreEqual("call_1", call.CallId);
        Assert.AreEqual("Intro", call.Arguments!["title"]);
        Assert.AreEqual(ChatFinishReason.ToolCalls, response.FinishReason);
    }

    [TestMethod]
    public async Task GetResponseAsync_ExplicitCallIds_AreKept()
    {
        ScriptedChatClient client = new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(new FunctionCallContent("c-a", "one"), new FunctionCallContent("c-b", "two")))
            .CreateClient();

        ChatResponse response = await client.GetResponseAsync(s_userHello);

        Assert.AreEqual("c-a,c-b", string.Join(",", response.Messages[0].Contents.OfType<FunctionCallContent>().Select(static call => call.CallId)));
    }

    [TestMethod]
    public async Task GetResponseAsync_RespondWithContents_ReturnsThoseContents()
    {
        ScriptedChatClient client = new ChatScript()
            .Turn(turn => turn.RespondWithContents(new TextContent("a"), new TextContent("b")))
            .CreateClient();

        ChatResponse response = await client.GetResponseAsync(s_userHello);

        Assert.HasCount(2, response.Messages[0].Contents);
    }

    // ------------------------------------------------------------------ request assertions

    [TestMethod]
    public async Task GetResponseAsync_RequestMatchesAllExpectations_Answers()
    {
        ChatMessage[] messages =
        [
            new ChatMessage(ChatRole.System, "be brief"),
            new ChatMessage(ChatRole.User, "make a deck about otters"),
        ];
        var options = new ChatOptions
        {
            ModelId = "m-1",
            Temperature = 0,
            Tools = [Tool("add_slide"), Tool("set_title")],
            ResponseFormat = ChatResponseFormat.ForJsonSchema(System.Text.Json.JsonElement.Parse("""{"type":"object"}"""), "Plan"),
        };
        ScriptedChatClient client = new ChatScript()
            .Turn(turn => turn
                .ExpectNonStreaming()
                .ExpectMessageCount(2)
                .ExpectRoles(ChatRole.System, ChatRole.User)
                .ExpectMessage(^1, ChatRole.User, "make a deck about otters")
                .ExpectMessageContains(0, "brief")
                .ExpectTools("set_title", "add_slide")
                .ExpectToolsInclude("add_slide")
                .ExpectJsonResponseFormat()
                .ExpectJsonSchema("Plan")
                .ExpectModelId("m-1")
                .ExpectOptions("temperature is 0", static o => o?.Temperature == 0)
                .Expect("two messages", static request => request.Messages.Count == 2)
                .Expect(static request => Assert.AreEqual(1, request.Number))
                .Respond("{}"))
            .CreateClient();

        ChatResponse response = await client.GetResponseAsync(messages, options);

        Assert.AreEqual("{}", response.Text);
        client.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task GetResponseAsync_WrongLastMessage_FailsWithTheTurnNumberAndTheRequest()
    {
        ScriptedChatClient client = new ChatScript()
            .Respond("ok")
            .Turn(turn => turn.Named("plan the deck").ExpectMessage(^1, ChatRole.User, "make a deck").Respond("planned"))
            .CreateClient();
        await client.GetResponseAsync(s_userHello);

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => client.GetResponseAsync([new ChatMessage(ChatRole.User, "something else")]));

        Assert.Contains("turn 2 of 2 ('plan the deck')", exception.Message);
        Assert.Contains("message ^1", exception.Message);
        Assert.Contains("expected text \"make a deck\" but it is \"something else\"", exception.Message);
        Assert.Contains("request 2 (non-streaming)", exception.Message);
    }

    [TestMethod]
    public async Task GetResponseAsync_SeveralMismatches_AreReportedTogether()
    {
        ScriptedChatClient client = new ChatScript()
            .Turn(turn => turn.ExpectMessageCount(3).ExpectNoTools().ExpectStreaming().Respond("x"))
            .CreateClient();
        var options = new ChatOptions { Tools = [Tool("only_tool")] };

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => client.GetResponseAsync(s_userHello, options));

        Assert.Contains("expected 3 messages but the request has 1", exception.Message);
        Assert.Contains("expected no tools but the request offers [only_tool]", exception.Message);
        Assert.Contains("expected a streaming request", exception.Message);
    }

    [TestMethod]
    public async Task GetResponseAsync_WrongTools_NamesMissingAndUnexpectedTools()
    {
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.ExpectTools("a", "b").Respond("x")).CreateClient();
        var options = new ChatOptions { Tools = [Tool("a"), Tool("c")] };

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => client.GetResponseAsync(s_userHello, options));

        Assert.Contains("missing [b]", exception.Message);
        Assert.Contains("unexpected [c]", exception.Message);
    }

    [TestMethod]
    public async Task GetResponseAsync_WrongResponseFormat_SaysWhatWasRequested()
    {
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.ExpectJsonSchema("Plan").Respond("x")).CreateClient();
        var options = new ChatOptions { ResponseFormat = ChatResponseFormat.Text };

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => client.GetResponseAsync(s_userHello, options));

        Assert.Contains("expected a json schema response format but the request asks for text", exception.Message);
    }

    [TestMethod]
    public async Task GetResponseAsync_MessageIndexOutOfRange_SaysSo()
    {
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.ExpectMessageContains(3, "x").Respond("x")).CreateClient();

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => client.GetResponseAsync(s_userHello));

        Assert.Contains("the request has 1 messages, so there is no message at 3", exception.Message);
    }

    [TestMethod]
    public async Task GetResponseAsync_CustomAssertionFails_ItsMessageBecomesTheMismatch()
    {
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.Expect(static request => Assert.IsNotNull(request.Options, "options were expected")).Respond("x")).CreateClient();

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => client.GetResponseAsync(s_userHello));

        Assert.Contains("options were expected", exception.Message);
    }

    [TestMethod]
    public async Task GetResponseAsync_ExpectedFunctionResult_IsCheckedByContentType()
    {
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.ExpectMessageHasContent<FunctionResultContent>(^1).Respond("done")).CreateClient();
        var toolMessage = new ChatMessage(ChatRole.Tool, [new FunctionResultContent("call_1", "ok")]);

        ChatResponse accepted = await client.GetResponseAsync([toolMessage]);
        ScriptedChatClient other = new ChatScript().Turn(turn => turn.ExpectMessageHasContent<FunctionResultContent>(^1).Respond("done")).CreateClient();
        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => other.GetResponseAsync(s_userHello));

        Assert.AreEqual("done", accepted.Text);
        Assert.Contains("expected FunctionResultContent content but it holds [TextContent]", exception.Message);
    }

    [TestMethod]
    public async Task GetResponseAsync_ExpectStreamingOnNonStreamingCall_Fails()
    {
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.ExpectStreaming().Respond("x")).CreateClient();

        await Assert.ThrowsAsync<ChatScriptException>(() => client.GetResponseAsync(s_userHello));
    }

    [TestMethod]
    public async Task GetResponseAsync_AfterTheClientReturned_RecordsTheMessagesAsTheyWereAtCallTime()
    {
        var messages = new List<ChatMessage> { new(ChatRole.User, "first") };
        var options = new ChatOptions { Temperature = 0.5f };
        ScriptedChatClient client = new ChatScript().Respond("a").CreateClient();

        await client.GetResponseAsync(messages, options);
        messages.Add(new ChatMessage(ChatRole.Assistant, "a"));
        options.Temperature = 1f;

        RecordedChatRequest recorded = client.Requests.Single();
        Assert.HasCount(1, recorded.Messages);
        Assert.AreEqual(0.5f, recorded.Options!.Temperature);
        Assert.IsFalse(recorded.IsStreaming);
        Assert.AreEqual(1, recorded.Number);
    }

    // ------------------------------------------------------------------ failures and exhaustion

    [TestMethod]
    public async Task GetResponseAsync_ThrowTurn_FaultsWithTheScriptedException()
    {
        var scripted = new InvalidOperationException("model unavailable");
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.Throw(scripted)).CreateClient();

        InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetResponseAsync(s_userHello));

        Assert.AreSame(scripted, thrown);
        client.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task GetStreamingResponseAsync_ThrowTurn_ThrowsOnTheFirstStep()
    {
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.Throw(new TimeoutException("slow"))).CreateClient();

        IAsyncEnumerable<ChatResponseUpdate> stream = client.GetStreamingResponseAsync(s_userHello);

        Assert.AreEqual(1, client.ConsumedTurnCount, "the request is matched when the method is called");
        await Assert.ThrowsAsync<TimeoutException>(() => ReadAllAsync(stream));
    }

    [TestMethod]
    public async Task GetStreamingResponseAsync_ThrowAfterChunks_YieldsTheChunksThenThrows()
    {
        ScriptedChatClient client = new ChatScript()
            .Turn(turn => turn.StreamText("a", "b", "c").ThrowAfterChunks(2, new IOException("connection lost")))
            .CreateClient();
        var received = new List<string>();

        await Assert.ThrowsAsync<IOException>(async () =>
        {
            await foreach (ChatResponseUpdate update in client.GetStreamingResponseAsync(s_userHello))
            {
                received.Add(update.Text);
            }
        });

        Assert.AreEqual("a,b", string.Join(",", received));
    }

    [TestMethod]
    public async Task GetResponseAsync_ThrowAfterChunks_ThrowsAtOnce()
    {
        ScriptedChatClient client = new ChatScript()
            .Turn(turn => turn.StreamText("a", "b").ThrowAfterChunks(1, new IOException("connection lost")))
            .CreateClient();

        await Assert.ThrowsAsync<IOException>(() => client.GetResponseAsync(s_userHello));
    }

    [TestMethod]
    public async Task GetStreamingResponseAsync_ThrowAfterMoreChunksThanExist_FailsTheScript()
    {
        ScriptedChatClient client = new ChatScript()
            .Turn(turn => turn.StreamText("a").ThrowAfterChunks(5, new IOException("lost")))
            .CreateClient();

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => ReadAllAsync(client.GetStreamingResponseAsync(s_userHello)));

        Assert.Contains("fails after 5 chunk(s), but its outcome has only 1", exception.Message);
    }

    [TestMethod]
    public async Task GetResponseAsync_CancelTurn_ThrowsOperationCanceledWithTheToken()
    {
        using var source = new CancellationTokenSource();
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.Cancel()).CreateClient();

        OperationCanceledException exception = await Assert.ThrowsAsync<OperationCanceledException>(() => client.GetResponseAsync(s_userHello, cancellationToken: source.Token));

        Assert.AreEqual(source.Token, exception.CancellationToken);
    }

    [TestMethod]
    public async Task GetResponseAsync_WaitForCancellationTurn_CompletesWhenTheCallerCancels()
    {
        using var source = new CancellationTokenSource();
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.WaitForCancellation()).CreateClient();

        Task<ChatResponse> pending = client.GetResponseAsync(s_userHello, cancellationToken: source.Token);
        Assert.IsFalse(pending.IsCompleted);
        await source.CancelAsync();

        await Assert.ThrowsAsync<TaskCanceledException>(() => pending);
        client.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task GetStreamingResponseAsync_WaitForCancellationTurn_ThrowsWhenTheCallerCancels()
    {
        using var source = new CancellationTokenSource();
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.WaitForCancellation()).CreateClient();

        Task<List<ChatResponseUpdate>> pending = ReadAllAsync(client.GetStreamingResponseAsync(s_userHello, cancellationToken: source.Token));
        Assert.IsFalse(pending.IsCompleted);
        await source.CancelAsync();

        await Assert.ThrowsAsync<TaskCanceledException>(() => pending);
    }

    [TestMethod]
    public async Task GetResponseAsync_WaitForCancellationWithoutAToken_FailsTheScriptInsteadOfHanging()
    {
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.WaitForCancellation()).CreateClient();

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => client.GetResponseAsync(s_userHello));

        Assert.Contains("no cancellable token", exception.Message);
    }

    [TestMethod]
    public async Task GetResponseAsync_TokenAlreadyCancelled_ThrowsAfterConsumingTheTurn()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        ScriptedChatClient client = new ChatScript().Respond("never seen").CreateClient();

        await Assert.ThrowsAsync<OperationCanceledException>(() => client.GetResponseAsync(s_userHello, cancellationToken: source.Token));

        Assert.AreEqual(1, client.ConsumedTurnCount);
    }

    [TestMethod]
    public async Task GetStreamingResponseAsync_CancelledBetweenChunks_StopsTheStream()
    {
        using var source = new CancellationTokenSource();
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.StreamText("a", "b", "c")).CreateClient();
        var received = new List<string>();

        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await foreach (ChatResponseUpdate update in client.GetStreamingResponseAsync(s_userHello, cancellationToken: source.Token))
            {
                received.Add(update.Text);
                await source.CancelAsync();
            }
        });

        Assert.AreEqual("a", string.Join(",", received));
    }

    [TestMethod]
    public async Task GetResponseAsync_ScriptExhausted_FailsWithTheRequestNumber()
    {
        ScriptedChatClient client = new ChatScript().Respond("only").CreateClient();
        await client.GetResponseAsync(s_userHello);

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => client.GetResponseAsync([new ChatMessage(ChatRole.User, "one more")]));

        Assert.Contains("request 2 arrived but the script has only 1 turn(s)", exception.Message);
        Assert.Contains("\"one more\"", exception.Message);
        Assert.HasCount(2, client.Requests);
    }

    [TestMethod]
    public async Task GetStreamingResponseAsync_ScriptExhausted_FailsOnTheFirstStep()
    {
        ScriptedChatClient client = new ChatScript().CreateClient();

        IAsyncEnumerable<ChatResponseUpdate> stream = client.GetStreamingResponseAsync(s_userHello);

        await Assert.ThrowsAsync<ChatScriptException>(() => ReadAllAsync(stream));
    }

    // ------------------------------------------------------------------ verification

    [TestMethod]
    public void VerifyAllConsumed_TurnsLeftOver_NamesTheFirstUnusedTurn()
    {
        ScriptedChatClient client = new ChatScript().Respond("a").Turn(turn => turn.Named("final answer").Respond("b")).CreateClient();

        ChatScriptException exception = Assert.Throws<ChatScriptException>(() => client.VerifyAllConsumed());

        Assert.Contains("2 of 2 scripted turns were never requested", exception.Message);
        Assert.Contains("turn 1 of 2", exception.Message);
    }

    [TestMethod]
    public async Task VerifyAllConsumed_ScriptViolationWasSwallowed_StillFails()
    {
        ScriptedChatClient client = new ChatScript().Turn(turn => turn.ExpectNoTools().Respond("a")).CreateClient();
        try
        {
            await client.GetResponseAsync(s_userHello, new ChatOptions { Tools = [Tool("t")] });
        }
        catch (ChatScriptException)
        {
            // The code under test caught the failure; the verification must still report it.
        }

        ChatScriptException exception = Assert.Throws<ChatScriptException>(() => client.VerifyAllConsumed());

        Assert.Contains("violated 1 time(s)", exception.Message);
        Assert.HasCount(1, client.Failures);
    }

    [TestMethod]
    public void ChatScriptException_IsAnMsTestAssertionFailure()
    {
        var exception = new ChatScriptException("m");

        Assert.IsInstanceOfType<AssertFailedException>(exception);
    }

    [TestMethod]
    public void VerifyAllConsumed_EmptyScriptWithoutRequests_Passes()
    {
        ScriptedChatClient client = new ChatScript().CreateClient();

        client.VerifyAllConsumed();
    }

    // ------------------------------------------------------------------ script construction and service lookup

    [TestMethod]
    public void CreateClient_TurnWithoutOutcome_Throws()
    {
        ChatScript script = new ChatScript().Turn(turn => turn.Named("empty").ExpectNoTools());

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => script.CreateClient());

        Assert.Contains("Scripted turn 1 ('empty') has no outcome", exception.Message);
    }

    [TestMethod]
    public void Respond_AfterThrow_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => new ChatTurn().Throw(new InvalidOperationException()).Respond("x"));
    }

    [TestMethod]
    public void Throw_AfterRespond_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => new ChatTurn().Respond("x").Throw(new InvalidOperationException()));
    }

    [TestMethod]
    public void Respond_Twice_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => new ChatTurn().Respond("x").Respond("y"));
    }

    [TestMethod]
    public void CreateClient_ScriptChangedAfterwards_DoesNotReachTheClient()
    {
        ChatScript script = new ChatScript().Respond("a");
        ScriptedChatClient client = script.CreateClient();

        script.Respond("b");

        Assert.AreEqual(1, client.TurnCount);
        Assert.AreEqual(2, script.Count);
    }

    [TestMethod]
    public void GetService_MetadataAndSelf_AreReturned()
    {
        ScriptedChatClient client = new ChatScript().CreateClient("model-x");

        ChatClientMetadata? metadata = client.GetService<ChatClientMetadata>();

        Assert.AreEqual("model-x", metadata!.DefaultModelId);
        Assert.AreEqual(ScriptedChatClient.ProviderName, metadata.ProviderName);
        Assert.AreSame(client, client.GetService<ScriptedChatClient>());
        Assert.AreSame(client, client.GetService<IChatClient>());
        Assert.IsNull(client.GetService<ChatClientMetadata>("some-key"));
        Assert.IsNull(client.GetService<string>());
    }

    [TestMethod]
    public async Task GetResponseAsync_SameScriptTwoClients_AreIndependent()
    {
        ChatScript script = new ChatScript().Respond("a");
        ScriptedChatClient one = script.CreateClient();
        ScriptedChatClient two = script.CreateClient();

        await one.GetResponseAsync(s_userHello);

        Assert.AreEqual(1, one.ConsumedTurnCount);
        Assert.AreEqual(0, two.ConsumedTurnCount);
    }

    [TestMethod]
    public void GetResponseAsync_NullMessages_ThrowsAtTheCall()
    {
        ScriptedChatClient client = new ChatScript().Respond("a").CreateClient();

        Assert.Throws<ArgumentNullException>(() => client.GetResponseAsync(null!));
        Assert.Throws<ArgumentNullException>(() => client.GetStreamingResponseAsync(null!));
    }
}
