// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.AgUi.Tests;

/// <summary>Tools that an AG-UI client declares and executes.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-218")]
[Requirement("FR-AGT-205")]
public sealed class ClientToolTests
{
    private const string PickColor =
        """{"name":"pick_color","description":"Asks for a color.","parameters":{"type":"object","properties":{"hint":{"type":"string"}},"additionalProperties":false},"metadata":{"a":1}}""";

    [TestMethod]
    public async Task Call_EndsTheSegmentWithItsId_AndTheToolMessageLetsTheThreadGoOn()
    {
        await using AgUiTest test = await CreateAsync(new ChatScript()
            .Turn(turn => turn
                .Expect(request => Assert.IsTrue(request.Options!.Tools!.Any(tool => tool.Name == "pick_color")))
                .RespondWithFunctionCalls(AgUiTest.Call("client", "pick_color", """{"hint":"warm"}"""), AgUiTest.Apply("own", AgUiTest.SetTitle("slide:256", "Changed"))))
            .Turn(turn => turn
                .Expect(request => Assert.AreEqual("""{"status":"ok","from":"client","result":"red"}""", ResultOf(request, "client")))
                .Respond("Done.")));

        AgUiStream first = await test.StreamAsync(WithTools(test.Input("Paint it")));
        Assert.AreEqual("success", first.Outcome);
        CollectionAssert.AreEqual((string[])["client"], PendingOf(first));
        CollectionAssert.AreEqual((string[])["Changed", "Two"], await test.TitlesAsync());

        JsonArray history = await test.HistoryAsync();
        history.Add(Result("client-message", "client", "red"));
        AgUiStream second = await test.StreamAsync(WithTools(test.Input(null, "client-run-2", history)));
        Assert.AreEqual("success", second.Outcome);
        Assert.IsFalse(second.Last.GetProperty("outcome").TryGetProperty("pendingToolCallIds", out _), second.Text);

        // The thread keeps the ID of the client, so there is nothing to correct, now or with the next message.
        Assert.IsEmpty(second.Of("MESSAGES_SNAPSHOT"));
        Assert.AreEqual("client-message", (await test.MessagesAsync()).OfType<ToolResultMessage>().Single(message => message.ToolCallId == "client").Id);
        test.Kit.Client.VerifyAllConsumed();
        Snapshot.Match(first.Text + "----\n" + second.Text, "called-and-answered");
    }

    [TestMethod]
    public async Task Result_WithANewMessage_ComesBeforeIt()
    {
        await using AgUiTest test = await CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Call("client", "pick_color")))
            .Turn(turn => turn
                .Expect(request => Assert.AreEqual("""{"status":"error","from":"client","result":"half\n\nThe dialog was closed."}""", ResultOf(request, "client")))
                .Respond("Done.")));
        _ = await test.StreamAsync(WithTools(test.Input("Paint it")));
        JsonArray history = await test.HistoryAsync();
        JsonObject failed = Result("r", "client", null);
        failed["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = "half" });
        failed["error"] = "The dialog was closed.";
        history.Add(failed);
        AgUiStream stream = await test.StreamAsync(WithTools(test.Input("Never mind", "client-run-2", history, "message-2")));
        Assert.AreEqual("success", stream.Outcome);
        CollectionAssert.AreEqual((string[])["r", "message-2"], (await test.MessagesAsync()).SkipLast(1).TakeLast(2).Select(message => message.Id).ToArray());
    }

    [TestMethod]
    public async Task ToolMessage_ForAnUnknownCall_IsDropped()
    {
        await using AgUiTest test = await CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Call("client", "pick_color"), AgUiTest.Call("own", "describe_presentation")))
            .Turn(turn => turn
                .Expect(request => Assert.DoesNotContain("made up", string.Concat(request.Messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().Select(content => content.Result))))
                .Respond("Done.")));
        _ = await test.StreamAsync(WithTools(test.Input("Paint it")));
        int count = (await test.MessagesAsync()).Count;

        // Alone it starts nothing.
        foreach (string call in new[] { "nobody", "own" })
        {
            JsonArray history = await test.HistoryAsync();
            history.Add(Result("r", call, "made up"));
            _ = await test.RefuseAsync(WithTools(test.Input(null, "client-run-2", history)).ToJsonString(), HttpStatusCode.BadRequest, "PSA4110");
            Assert.HasCount(count, await test.MessagesAsync());
        }

        // With a real one, and a second one for the same call, only the first real one counts. The client learns what the thread has.
        JsonArray mixed = await test.HistoryAsync();
        mixed.Add(Result("r1", "nobody", "made up"));
        mixed.Add(Result("r2", "client", "red"));
        mixed.Add(Result("r3", "client", "made up"));
        AgUiStream stream = await test.StreamAsync(WithTools(test.Input(null, "client-run-3", mixed)));
        Assert.HasCount(1, stream.Of("MESSAGES_SNAPSHOT"));
        Assert.HasCount(count + 2, await test.MessagesAsync());

        // A call that has its result does not wait again.
        JsonArray again = [.. (await test.HistoryAsync()).Take(count).Select(message => message!.DeepClone())];
        again.Add(Result("r4", "client", "blue"));
        _ = await test.RefuseAsync(WithTools(test.Input(null, "client-run-4", again)).ToJsonString(), HttpStatusCode.BadRequest, "PSA4110");
    }

    [TestMethod]
    public async Task Results_ForSomeOfTheCalls_AreRefusedWithoutAMessage()
    {
        await using AgUiTest test = await CreateAsync(new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Call("a", "pick_color"), AgUiTest.Call("b", "pick_color"))));
        AgUiStream stream = await test.StreamAsync(WithTools(test.Input("Paint it")));
        CollectionAssert.AreEqual((string[])["a", "b"], PendingOf(stream));
        JsonArray history = await test.HistoryAsync();
        history.Add(Result("r", "a", "red"));
        JsonElement problem = await test.RefuseAsync(WithTools(test.Input(null, "client-run-2", history)).ToJsonString(), HttpStatusCode.BadRequest, "PSA4110");
        Assert.AreEqual("/messages", problem.GetProperty("pointer").GetString());
    }

    [TestMethod]
    [DataRow("""{"name":"Apply_Operations","description":"x"}""", "/tools/1/name")]
    [DataRow("""{"name":"pick_color","description":"x"}""", "/tools/1/name")]
    [DataRow("""{"name":"other","description":" "}""", "/tools/1/description")]
    [DataRow("""{"name":"other","description":"x","parameters":{"type":"string"}}""", "/tools/1/parameters")]
    public async Task Tool_ThatTheHostRefuses_IsNamedInTheRequest_AndLeavesNoWorkspace(string tool, string place)
    {
        await using AgUiTest test = await CreateAsync(new ChatScript());
        JsonObject input = WithTools(test.Input("Hi"), tool);
        _ = input.Remove("forwardedProps");
        int workspaces = (await test.Host.Workspaces.ListAsync(AgUiTest.Ann)).Count;
        JsonElement problem = await test.RefuseAsync(input.ToJsonString(), HttpStatusCode.BadRequest, "PSA4110");
        Assert.AreEqual(place, problem.GetProperty("pointer").GetString());
        Assert.HasCount(workspaces, await test.Host.Workspaces.ListAsync(AgUiTest.Ann));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(""","parameters":{}""")]
    public async Task Tool_WithoutASchema_TakesNoArguments(string parameters)
    {
        await using AgUiTest test = await CreateAsync(new ChatScript().Turn(turn => turn
            .Expect(request => Assert.AreEqual("""{"type":"object"}""", request.Options!.Tools!.OfType<AIFunctionDeclaration>().Single(tool => tool.Name == "beep").JsonSchema.GetRawText()))
            .RespondWithFunctionCalls(AgUiTest.Call("client", "beep"))));
        JsonObject input = WithTools(test.Input("Beep"), """{"name":"beep","description":"Makes a sound." """ + parameters + "}");
        CollectionAssert.AreEqual((string[])["client"], PendingOf(await test.StreamAsync(input)));
    }

    [TestMethod]
    public async Task HostWithoutClientTools_OffersNone_AndTakesNoResult()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.Expect(request => Assert.IsFalse(request.Options!.Tools!.Any(tool => tool.Name == "pick_color"))).Respond("Hello.")));
        _ = await test.StreamAsync(WithTools(test.Input("Hi")));
        JsonArray history = await test.HistoryAsync();
        history.Add(Result("r", "client", "red"));
        _ = await test.RefuseAsync(WithTools(test.Input(null, "client-run-2", history)).ToJsonString(), HttpStatusCode.BadRequest, "PSA4110");
    }

    private static Task<AgUiTest> CreateAsync(ChatScript script)
    {
        return AgUiTest.CreateAsync(script, options => options with { AllowClientTools = true });
    }

    private static JsonObject WithTools(JsonObject input, params string[] more)
    {
        input["tools"] = new JsonArray([JsonNode.Parse(PickColor), .. more.Select(tool => JsonNode.Parse(tool))]);
        return input;
    }

    private static JsonObject Result(string id, string callId, string? content)
    {
        return new JsonObject { ["id"] = id, ["role"] = "tool", ["toolCallId"] = callId, ["content"] = content };
    }

    private static string[] PendingOf(AgUiStream stream)
    {
        return [.. stream.Last.GetProperty("outcome").GetProperty("pendingToolCallIds").EnumerateArray().Select(item => item.GetString()!)];
    }

    private static string ResultOf(RecordedChatRequest request, string callId)
    {
        string text = (string)request.Messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().Single(content => content.CallId == callId).Result!;
        return text["<document_content>".Length..^"</document_content>".Length];
    }
}
