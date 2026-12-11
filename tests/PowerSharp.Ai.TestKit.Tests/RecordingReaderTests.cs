// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Testing;

namespace PowerSharp.Ai.TestKit.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AIS-005")]
[Requirement("TR-AIS-001")]
public sealed class RecordingReaderTests
{
    private const string Header = """
        "format": "powersharp.chat-recording",
        "version": 1,
        """;

    private static readonly ChatMessage[] s_userHello = [new ChatMessage(ChatRole.User, "hello")];

    private static string Recording(string turns, string extra = "")
    {
        return "{" + Header + extra + "\"turns\": [" + turns + "]}";
    }

    private static AIFunction Tool(string name)
    {
        return AIFunctionFactory.Create(() => name, name);
    }

    private static FormatException Rejects(string json)
    {
        return Assert.Throws<FormatException>(() => RecordingReader.Parse(json, "test.json"));
    }

    // ------------------------------------------------------------------ replay

    [TestMethod]
    public async Task Parse_TextResponses_ReplayTurnByTurn()
    {
        ChatScript script = RecordingReader.Parse(Recording("""
            { "response": { "text": "first" } },
            { "response": { "text": "second" } }
            """));
        ScriptedChatClient client = script.CreateClient();

        ChatResponse first = await client.GetResponseAsync(s_userHello);
        ChatResponse second = await client.GetResponseAsync(s_userHello);

        Assert.AreEqual(2, script.Count);
        Assert.AreEqual("first", first.Text);
        Assert.AreEqual("second", second.Text);
        Assert.AreEqual(ChatFinishReason.Stop, first.FinishReason);
        Assert.AreEqual(ChatRole.Assistant, first.Messages[0].Role);
        client.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task Parse_FunctionCallResponse_ReplaysAToolCallWithJsonArguments()
    {
        ScriptedChatClient client = RecordingReader.Parse(Recording("""
            {
              "response": {
                "messages": [
                  { "contents": [
                      { "type": "text", "text": "Adding it." },
                      { "type": "functionCall", "callId": "call_a", "name": "add_slide", "arguments": { "title": "Intro", "index": 2, "visible": true } }
                  ] }
                ],
                "usage": { "inputTokens": 12, "outputTokens": 3 }
              }
            }
            """)).CreateClient();

        ChatResponse response = await client.GetResponseAsync(s_userHello);

        FunctionCallContent call = response.Messages[0].Contents.OfType<FunctionCallContent>().Single();
        Assert.AreEqual("call_a", call.CallId);
        Assert.AreEqual("add_slide", call.Name);
        Assert.AreEqual("Intro", ((System.Text.Json.JsonElement)call.Arguments!["title"]!).GetString());
        Assert.AreEqual(2, ((System.Text.Json.JsonElement)call.Arguments["index"]!).GetInt32());
        Assert.AreEqual("Adding it.", response.Text);
        Assert.AreEqual(ChatFinishReason.ToolCalls, response.FinishReason);
        Assert.AreEqual(12, response.Usage!.InputTokenCount);
        Assert.AreEqual(3, response.Usage.OutputTokenCount);
    }

    [TestMethod]
    public async Task Parse_FunctionCallRecording_DrivesTheFunctionCallLoop()
    {
        ScriptedChatClient client = RecordingReader.Parse(Recording("""
            { "response": { "messages": [ { "contents": [ { "type": "functionCall", "callId": "c1", "name": "add_slide", "arguments": { "title": "Intro" } } ] } ] } },
            { "request": { "roles": ["user", "assistant", "tool"] }, "response": { "text": "done" } }
            """)).CreateClient();
        AIFunction addSlide = AIFunctionFactory.Create((string title) => "slide:" + title, "add_slide");

        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(client, s_userHello, new ChatOptions { Tools = [addSlide] });

        Assert.AreEqual("done", result.Text);
        Assert.AreEqual("slide:Intro", result.Invocations.Single().ResultText);
    }

    [TestMethod]
    public async Task Parse_ChunksOnly_StreamsTheChunksAndJoinsThemForNonStreaming()
    {
        ChatScript script = RecordingReader.Parse(Recording("""
            { "response": { "chunks": ["Hel", "lo"] } },
            { "response": { "chunks": ["Hel", "lo"] } }
            """));
        ScriptedChatClient client = script.CreateClient();

        List<ChatResponseUpdate> updates = [];
        await foreach (ChatResponseUpdate update in client.GetStreamingResponseAsync(s_userHello))
        {
            updates.Add(update);
        }

        ChatResponse joined = await client.GetResponseAsync(s_userHello);

        Assert.AreEqual("Hel|lo", string.Join("|", updates.Select(static update => update.Text)));
        Assert.AreEqual("Hello", joined.Text);
    }

    [TestMethod]
    public async Task Parse_TextAndChunks_UsesTheTextForNonStreamingAndTheChunksForStreaming()
    {
        ScriptedChatClient client = RecordingReader.Parse(Recording("""
            { "response": { "text": "Hello", "chunks": ["H", "ello"] } },
            { "response": { "text": "Hello", "chunks": ["H", "ello"] } }
            """)).CreateClient();

        ChatResponse whole = await client.GetResponseAsync(s_userHello);
        List<ChatResponseUpdate> updates = [];
        await foreach (ChatResponseUpdate update in client.GetStreamingResponseAsync(s_userHello))
        {
            updates.Add(update);
        }

        Assert.AreEqual("Hello", whole.Text);
        Assert.HasCount(2, updates);
    }

    [TestMethod]
    public async Task Parse_FinishReasonAndRole_AreHonoured()
    {
        ScriptedChatClient client = RecordingReader.Parse(Recording("""
            { "response": { "messages": [ { "role": "system", "text": "cut" } ], "finishReason": "length" } },
            { "response": { "text": "x", "finishReason": "refusal" } }
            """)).CreateClient();

        ChatResponse first = await client.GetResponseAsync(s_userHello);
        ChatResponse second = await client.GetResponseAsync(s_userHello);

        Assert.AreEqual(ChatFinishReason.Length, first.FinishReason);
        Assert.AreEqual(ChatRole.System, first.Messages[0].Role);
        Assert.AreEqual(new ChatFinishReason("refusal"), second.FinishReason);
    }

    [TestMethod]
    public async Task Parse_ReplayedByTwoClients_ShareNoResponseInstance()
    {
        ChatScript script = RecordingReader.Parse(Recording("""{ "response": { "text": "once" } }"""));

        ChatResponse first = await script.CreateClient().GetResponseAsync(s_userHello);
        ChatResponse second = await script.CreateClient().GetResponseAsync(s_userHello);

        Assert.AreNotSame(first, second);
        Assert.AreNotSame(first.Messages[0], second.Messages[0]);
    }

    // ------------------------------------------------------------------ request assertions

    [TestMethod]
    public async Task Parse_RequestAssertions_AreChecked()
    {
        ScriptedChatClient client = RecordingReader.Parse(Recording("""
            {
              "name": "plan",
              "request": {
                "streaming": false,
                "messageCount": 2,
                "roles": ["system", "user"],
                "lastMessage": { "role": "user", "text": "make a deck" },
                "lastMessageContains": "deck",
                "tools": ["set_title", "add_slide"],
                "toolsInclude": ["add_slide"],
                "responseFormat": "jsonSchema",
                "schemaName": "Plan",
                "modelId": "m-1"
              },
              "response": { "text": "{}" }
            }
            """)).CreateClient();
        var options = new ChatOptions
        {
            ModelId = "m-1",
            Tools = [Tool("add_slide"), Tool("set_title")],
            ResponseFormat = ChatResponseFormat.ForJsonSchema(System.Text.Json.JsonElement.Parse("""{"type":"object"}"""), "Plan"),
        };

        ChatResponse response = await client.GetResponseAsync([new ChatMessage(ChatRole.System, "be brief"), new ChatMessage(ChatRole.User, "make a deck")], options);

        Assert.AreEqual("{}", response.Text);
        client.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task Parse_RequestDoesNotMatch_FailsWithTheTurnNameAndTheMismatch()
    {
        ScriptedChatClient client = RecordingReader.Parse(Recording("""
            { "name": "plan the deck", "request": { "lastMessage": { "role": "user", "text": "make a deck" }, "noTools": true, "streaming": true }, "response": { "text": "x" } }
            """)).CreateClient();

        ChatScriptException exception = await Assert.ThrowsAsync<ChatScriptException>(() => client.GetResponseAsync(s_userHello, new ChatOptions { Tools = [Tool("t")] }));

        Assert.Contains("turn 1 of 1 ('plan the deck')", exception.Message);
        Assert.Contains("expected text \"make a deck\" but it is \"hello\"", exception.Message);
        Assert.Contains("expected no tools", exception.Message);
        Assert.Contains("expected a streaming request", exception.Message);
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("text")]
    [DataRow("json")]
    public async Task Parse_ResponseFormatKinds_AreChecked(string format)
    {
        ScriptedChatClient client = RecordingReader.Parse(Recording("{ \"request\": { \"responseFormat\": \"" + format + "\" }, \"response\": { \"text\": \"x\" } }")).CreateClient();
        ChatOptions? options = format switch
        {
            "text" => new ChatOptions { ResponseFormat = ChatResponseFormat.Text },
            "json" => new ChatOptions { ResponseFormat = ChatResponseFormat.Json },
            _ => null,
        };

        ChatResponse response = await client.GetResponseAsync(s_userHello, options);

        Assert.AreEqual("x", response.Text);
    }

    // ------------------------------------------------------------------ failures

    [TestMethod]
    public async Task Parse_ThrowFailure_FaultsTheCallWithTheMessage()
    {
        ScriptedChatClient client = RecordingReader.Parse(Recording("""{ "failure": { "kind": "throw", "message": "429 rate limited" } }""")).CreateClient();

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetResponseAsync(s_userHello));

        Assert.AreEqual("429 rate limited", exception.Message);
    }

    [TestMethod]
    public async Task Parse_CancelFailure_ThrowsAnOperationCanceledException()
    {
        ScriptedChatClient client = RecordingReader.Parse(Recording("""{ "failure": { "kind": "cancel" } }""")).CreateClient();
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAsync<OperationCanceledException>(() => client.GetResponseAsync(s_userHello, cancellationToken: cancellation.Token));
    }

    [TestMethod]
    public async Task Parse_FailureAfterChunks_DeliversTheChunksFirst()
    {
        ScriptedChatClient client = RecordingReader.Parse(Recording("""
            { "response": { "chunks": ["a", "b", "c"] }, "failure": { "kind": "throw", "afterChunks": 2, "message": "connection reset" } }
            """)).CreateClient();
        List<string> received = [];

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (ChatResponseUpdate update in client.GetStreamingResponseAsync(s_userHello))
            {
                received.Add(update.Text);
            }
        });

        Assert.AreEqual("a,b", string.Join(",", received));
        Assert.AreEqual("connection reset", exception.Message);
    }

    // ------------------------------------------------------------------ metadata and files

    [TestMethod]
    public void ParseRecording_Metadata_IsReadAndUsedByTheClient()
    {
        ChatRecording recording = RecordingReader.ParseRecording(Recording(
            """{ "response": { "text": "x" } }""",
            """
            "name": "n", "description": "d", "model": { "provider": "local", "id": "small-7b", "recordedAt": "2026-12-01T10:00:00Z" },
            """));

        Assert.AreEqual("n", recording.Name);
        Assert.AreEqual("d", recording.Description);
        Assert.AreEqual("local", recording.Provider);
        Assert.AreEqual("small-7b", recording.ModelId);
        Assert.AreEqual("small-7b", recording.CreateClient().GetService<ChatClientMetadata>()!.DefaultModelId);
    }

    [TestMethod]
    public void ParseRecording_NoModel_UsesTheDefaultModelId()
    {
        ChatRecording recording = RecordingReader.ParseRecording(Recording("""{ "response": { "text": "x" } }"""));

        Assert.AreEqual(ScriptedChatClient.DefaultModelId, recording.CreateClient().GetService<ChatClientMetadata>()!.DefaultModelId);
    }

    [TestMethod]
    public async Task Load_File_ReadsTheRecording()
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllText("conversation.json", Recording("""{ "response": { "text": "from a file" } }"""));

        ScriptedChatClient client = RecordingReader.Load(path).CreateClient();

        ChatResponse response = await client.GetResponseAsync(s_userHello);
        Assert.AreEqual("from a file", response.Text);
    }

    [TestMethod]
    public void Parse_CommentsAndTrailingCommas_AreAccepted()
    {
        ChatScript script = RecordingReader.Parse("""
            {
              // a hand-edited recording
              "format": "powersharp.chat-recording", "version": 1,
              "turns": [ { "response": { "text": "x", }, }, ],
            }
            """);

        Assert.AreEqual(1, script.Count);
    }

    // ------------------------------------------------------------------ format errors

    [TestMethod]
    public void Parse_WrongFormatName_NamesTheExpectedOne()
    {
        FormatException exception = Rejects("""{ "format": "other", "version": 1, "turns": [] }""");

        Assert.Contains("test.json", exception.Message);
        Assert.Contains("powersharp.chat-recording", exception.Message);
        Assert.Contains("format", exception.Message);
    }

    [TestMethod]
    public void Parse_UnsupportedVersion_IsRejected()
    {
        FormatException exception = Rejects("""{ "format": "powersharp.chat-recording", "version": 2, "turns": [ { "response": { "text": "x" } } ] }""");

        Assert.Contains("version", exception.Message);
        Assert.Contains("expected 1 but it is 2", exception.Message);
    }

    [TestMethod]
    public void Parse_NoTurns_IsRejected()
    {
        FormatException exception = Rejects("""{ "format": "powersharp.chat-recording", "version": 1, "turns": [] }""");

        Assert.Contains("at least one turn", exception.Message);
    }

    [TestMethod]
    public void Parse_UnknownProperty_IsRejectedWithItsPath()
    {
        FormatException exception = Rejects(Recording("""{ "response": { "txt": "typo" } }"""));

        Assert.Contains("turns[0].response", exception.Message);
        Assert.Contains("txt", exception.Message);
        Assert.IsInstanceOfType<System.Text.Json.JsonException>(exception.InnerException);
    }

    [TestMethod]
    public void Parse_NotJson_IsRejected()
    {
        FormatException exception = Rejects("not json at all");

        Assert.Contains("test.json", exception.Message);
    }

    [TestMethod]
    public void Parse_TurnWithoutResponseOrFailure_IsRejected()
    {
        FormatException exception = Rejects(Recording("""{ "name": "empty" }"""));

        Assert.Contains("turns[0]", exception.Message);
        Assert.Contains("a response or a failure", exception.Message);
    }

    [TestMethod]
    public void Parse_UnknownContentType_NamesThePlace()
    {
        FormatException exception = Rejects(Recording("""{ "response": { "messages": [ { "contents": [ { "type": "text", "text": "a" }, { "type": "image" } ] } ] } }"""));

        Assert.Contains("turns[0].response.messages[0].contents[1].type", exception.Message);
        Assert.Contains("image", exception.Message);
    }

    [TestMethod]
    public void Parse_FunctionCallWithoutName_NamesThePlace()
    {
        FormatException exception = Rejects(Recording("""{ "response": { "messages": [ { "contents": [ { "type": "functionCall", "callId": "c" } ] } ] } }"""));

        Assert.Contains("contents[0].name", exception.Message);
    }

    [TestMethod]
    public void Parse_TextAndMessages_AreMutuallyExclusive()
    {
        FormatException exception = Rejects(Recording("""{ "response": { "text": "a", "messages": [ { "text": "b" } ] } }"""));

        Assert.Contains("either text or messages", exception.Message);
    }

    [TestMethod]
    public void Parse_FailureAndResponse_AreMutuallyExclusiveWithoutAfterChunks()
    {
        FormatException exception = Rejects(Recording("""{ "response": { "text": "a" }, "failure": { "kind": "throw" } }"""));

        Assert.Contains("afterChunks", exception.Message);
    }

    [TestMethod]
    public void Parse_UnknownFailureKind_IsRejected()
    {
        FormatException exception = Rejects(Recording("""{ "failure": { "kind": "explode" } }"""));

        Assert.Contains("unknown failure kind \"explode\"", exception.Message);
    }

    [TestMethod]
    public void Parse_UnknownResponseFormat_IsRejected()
    {
        FormatException exception = Rejects(Recording("""{ "request": { "responseFormat": "xml" }, "response": { "text": "a" } }"""));

        Assert.Contains("turns[0].request.responseFormat", exception.Message);
    }

    [TestMethod]
    public void Parse_SchemaNameWithoutJsonSchema_IsRejected()
    {
        FormatException exception = Rejects(Recording("""{ "request": { "responseFormat": "json", "schemaName": "Plan" }, "response": { "text": "a" } }"""));

        Assert.Contains("schemaName", exception.Message);
    }
}
