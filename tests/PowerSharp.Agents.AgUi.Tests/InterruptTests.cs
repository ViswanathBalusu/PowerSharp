// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-208")]
[Requirement("FR-AGT-209")]
[Requirement("FR-AGT-210")]
[Requirement("FR-AGT-142")]
public sealed class InterruptTests
{
    private const string Approve = """{"approved":true}""";

    [TestMethod]
    [DataRow("approval", "apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide:256"]}]}""")]
    [DataRow("choice", "ask_user", """{"title":"Audience?","message":"It decides the tone.","options":[{"id":"a","label":"The board"},{"id":"b","label":"The team"}]}""")]
    [DataRow("input", "ask_user", """{"title":"About you","fields":[{"name":"team","label":"Team","type":"string","required":true},{"name":"size","label":"Size","type":"integer"}]}""")]
    [DataRow("outlineReview", "build_from_outline", """{"outline":{"slides":[{"kind":"title","title":"Plan"}]}}""")]
    public async Task Question_OfEachKind_HasItsGoldenInterrupt(string kind, string tool, string arguments)
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Call("call-1", tool, arguments))));
        AgUiStream stream = await test.StreamAsync(test.Input("Go."));
        Assert.AreEqual("interrupt", stream.Outcome);
        CollectionAssert.AreEqual((string[])["STATE_SNAPSHOT", "MESSAGES_SNAPSHOT", "RUN_FINISHED"], stream.Types[^3..]);
        JsonElement interrupt = Assert.ContainsSingle(stream.Interrupts);
        Assert.AreEqual(kind, interrupt.GetProperty("metadata").GetProperty("powersharp").GetProperty("kind").GetString());
        Assert.AreEqual("waiting", stream.State!.Value.GetProperty("run").GetProperty("state").GetString());

        // The messages at the end are the thread, with the call that waits.
        Assert.IsTrue(JsonNode.DeepEquals(await test.HistoryAsync(), JsonNode.Parse(stream.Of("MESSAGES_SNAPSHOT")[^1].GetProperty("messages").GetRawText())));
        Snapshot.Match(JsonNode.Parse(interrupt.GetRawText())!.ToJsonString(new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" }) + "\n", kind);
    }

    [TestMethod]
    [DataRow(Approve, "Two", 1)]
    [DataRow("""{"approved":false,"comment":"Keep it"}""", "One", 2)]
    [DataRow(null, "One", 2)]
    public async Task Answer_LetsTheSameRunGoOn(string? payload, string title, int slides)
    {
        await using AgUiTest test = await AskAsync(1);
        AgUiStream asked = await test.StreamAsync(test.Input("Delete it."));
        string run = asked.State!.Value.GetProperty("run").GetProperty("id").GetString()!;
        AgUiStream stream = await test.StreamAsync(await test.ResumeAsync("client-run-2", AgUiTest.Answer(IdOf(asked), payload)));
        Assert.AreEqual("success", stream.Outcome);
        Assert.AreEqual(run, stream.State!.Value.GetProperty("run").GetProperty("id").GetString());
        Assert.IsEmpty(stream.Of("MESSAGES_SNAPSHOT"), "The client has the thread.");
        Assert.IsEmpty(stream.Events.Where(item => StreamRules.TypeOf(item) is "TOOL_CALL_START" or "TOOL_CALL_ARGS" or "TOOL_CALL_END"));
        Assert.AreEqual("call-1", Assert.ContainsSingle(stream.Of("TOOL_CALL_RESULT")).GetProperty("toolCallId").GetString());
        string?[] titles = await test.TitlesAsync();
        Assert.HasCount(slides, titles);
        Assert.AreEqual(title, titles[0]);
    }

    [TestMethod]
    [Requirement("SR-AGT-002")]
    public async Task WrongAnswer_IsAnErrorAndLeavesTheQuestionOpen()
    {
        await using AgUiTest test = await AskAsync(1);
        AgUiStream asked = await test.StreamAsync(test.Input("Delete it."));
        string before = (await test.StateAsync()).ToJson();
        int messages = (await test.MessagesAsync()).Count;
        JsonObject good = AgUiTest.Answer(IdOf(asked), Approve);
        (string Code, JsonObject Input)[] cases =
        [
            ("PSA4104", await test.ResumeAsync("r", AgUiTest.Answer("no-such-interrupt", Approve))),
            ("PSA4106", await test.ResumeAsync("r", AgUiTest.Answer(IdOf(asked), """{"approved":"yes"}"""))),
            ("PSA4106", await test.ResumeAsync("r", new JsonObject { ["interruptId"] = IdOf(asked), ["status"] = "resolved" })),
            ("PSA4103", test.Input("Yes, I approve.", "r", await test.HistoryAsync(), "message-2")),
            ("PSA4103", test.Input(null, "r", await test.HistoryAsync())),
        ];
        foreach ((string code, JsonObject input) in cases)
        {
            AgUiStream stream = await test.StreamAsync(input);
            stream.AssertError(code);
            CollectionAssert.AreEqual((string[])["RUN_ERROR"], stream.Types);
            Assert.AreEqual(before, (await test.StateAsync()).ToJson(), code);
            Assert.HasCount(messages, await test.MessagesAsync());
        }

        // An answer and a new message are two things at once, and nobody else can answer.
        JsonObject both = test.Input("And more", "r", await test.HistoryAsync(), "message-2");
        both["resume"] = new JsonArray(good.DeepClone());
        _ = await test.RefuseAsync(both.ToJsonString(), HttpStatusCode.BadRequest, "PSA4110");
        JsonObject foreign = await test.ResumeAsync("r", good.DeepClone().AsObject());
        _ = await test.RefuseAsync(foreign.ToJsonString(), HttpStatusCode.NotFound, "PSA4101", AgUiTest.Bob);
        Assert.AreEqual(before, (await test.StateAsync()).ToJson());

        // The right one still works. Sent again it has the same outcome and does nothing twice (FR-AGT-132), and another one comes too late.
        Assert.AreEqual("success", (await test.StreamAsync(await test.ResumeAsync("r", good.DeepClone().AsObject()))).Outcome);
        string after = (await test.StateAsync()).ToJson();
        Assert.AreEqual("success", (await test.StreamAsync(await test.ResumeAsync("r", good.DeepClone().AsObject()))).Outcome);
        (await test.StreamAsync(await test.ResumeAsync("r", AgUiTest.Answer(IdOf(asked), """{"approved":false}""")))).AssertError("PSA4104");
        Assert.AreEqual(after, (await test.StateAsync()).ToJson());
        Assert.HasCount(1, await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Question_InASecondThread_DoesNotTakeTheAnswerOfTheFirst()
    {
        await using AgUiTest test = await AskAsync(0);
        AgUiStream asked = await test.StreamAsync(test.Input("Delete it."));
        _ = await test.Host.Threads.CreateAsync(AgUiTest.Ann, test.Workspace, "thread-2");
        JsonObject input = test.Input(null, "r");
        input["threadId"] = "thread-2";
        input["resume"] = new JsonArray(AgUiTest.Answer(IdOf(asked), Approve));
        (await test.StreamAsync(input)).AssertError("PSA4104");
        Assert.AreEqual(RunState.Waiting, (await test.StateAsync()).Run!.State);
    }

    [TestMethod]
    public async Task Answer_WithAnOldHistory_BringsTheThreadBack()
    {
        await using AgUiTest test = await AskAsync(1);
        AgUiStream asked = await test.StreamAsync(test.Input("Delete it."));
        JsonObject input = test.Input(null, "r");
        input["resume"] = new JsonArray(AgUiTest.Answer(IdOf(asked), Approve));
        AgUiStream stream = await test.StreamAsync(input);
        Assert.AreEqual("success", stream.Outcome);
        Assert.AreEqual("MESSAGES_SNAPSHOT", stream.Types[1]);
        Assert.IsTrue((await test.MessagesAsync()).All(message => !message.IsDetached), "An answer never rewinds.");
    }

    private static Task<AgUiTest> AskAsync(int answers)
    {
        ChatScript script = new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(
            AgUiTest.Call("call-1", "apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide:256"]}]}""")));
        for (int i = 0; i < answers; i++)
        {
            _ = script.Respond("Done.");
        }

        return AgUiTest.CreateAsync(script);
    }

    private static string IdOf(AgUiStream asked)
    {
        return Assert.ContainsSingle(asked.Interrupts).GetProperty("id").GetString()!;
    }
}
