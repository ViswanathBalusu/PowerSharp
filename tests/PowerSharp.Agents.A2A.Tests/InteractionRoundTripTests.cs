// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>Questions of the agent and the answers to them, which another agent may pass on.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-261")]
[Requirement("FR-AGT-142")]
[Requirement("SR-AGT-022")]
public sealed class InteractionRoundTripTests
{
    private const string Delete = """{"ops":[{"op":"deleteSlide","slides":["slide:256"]}]}""";
    private const string Choose = """{"title":"Audience?","message":"It decides the tone.","options":[{"id":"a","label":"The board"},{"id":"b","label":"The team"}]}""";
    private const string AskTwo = """{"title":"About you","fields":[{"name":"team","label":"Team","type":"string","required":true},{"name":"size","label":"Size","type":"integer"}]}""";
    private const string AskOne = """{"title":"About you","fields":[{"name":"team","label":"Team","type":"string","required":true}]}""";
    private const string AskNumber = """{"title":"About you","fields":[{"name":"size","label":"Size","type":"integer","required":true}]}""";
    private const string Outline = """{"outline":{"slides":[{"kind":"title","title":"Plan"}]}}""";

    public static IEnumerable<object?[]> Kinds =>
    [
        ["approval", "apply_operations", Delete, """{"approved":true}"""],
        ["choice", "ask_user", Choose, """{"choice":"b"}"""],
        ["input", "ask_user", AskTwo, """{"team":"Sales","size":4}"""],
        ["outlineReview", "build_from_outline", Outline, """{"approved":true,"editedArgs":{"outline":{"slides":[{"kind":"title","title":"A better plan"}]}}}"""],
    ];

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public async Task Question_OfEachKind_HasItsGoldenMessage_AndGoesOnWithTheAnswer(string kind, string tool, string arguments, string payload)
    {
        foreach (Way way in Enum.GetValues<Way>())
        {
            await using A2ATest test = await AskAsync(tool, arguments, 1);
            JsonElement asked = await test.SendAsync(test.Message("Go."), way);
            JsonElement question = Assert.ContainsSingle(A2ATest.QuestionsOf(asked));
            Assert.AreEqual(kind, question.GetProperty("kind").GetString());
            JsonElement status = asked.GetProperty("status");
            Snapshot.Match(JsonNode.Parse(status.GetRawText())!.ToJsonString(new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" }) + "\n", kind);

            JsonElement done = await test.SendAsync(test.Message([A2ATest.Answer(question.GetProperty("id").GetString()!, payload)], A2ATest.ContextOf(asked), A2ATest.IdOf(asked)), way);
            Assert.AreEqual(TaskStates.Completed, A2ATest.StateOf(done), done.GetRawText());
            Assert.AreEqual(A2ATest.IdOf(asked), A2ATest.IdOf(done), "It is the same task.");
            Assert.AreEqual("Done.", A2ATest.TextOf(done));
            string?[] titles = await test.TitlesAsync();
            Assert.AreEqual(kind switch { "approval" => "Two", "outlineReview" => "A better plan", _ => "One" }, titles[0], string.Join(", ", titles));
        }
    }

    [TestMethod]
    [DataRow("""{"approved":false,"comment":"Keep it"}""")]
    [DataRow(null)]
    public async Task Refusal_ChangesNothing_AndTheAgentGoesOn(string? payload)
    {
        await using A2ATest test = await AskAsync("apply_operations", Delete, 1);
        JsonElement asked = await test.SendAsync(test.Message("Delete it."));
        JsonElement done = await test.SendAsync(test.Message([A2ATest.Answer(A2ATest.QuestionOf(asked), payload)], taskId: A2ATest.IdOf(asked)));
        Assert.AreEqual(TaskStates.Completed, A2ATest.StateOf(done));
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    [DataRow("apply_operations", Delete, "Yes, I approve.")]
    [DataRow("apply_operations", Delete, """{"approved":true}""")]
    [DataRow("ask_user", Choose, "b")]
    [DataRow("ask_user", AskTwo, "Sales")]
    [DataRow("ask_user", AskNumber, "4")]
    [DataRow("build_from_outline", Outline, "approved")]
    public async Task Text_AnswersNoQuestion_ButThatOfOneText(string tool, string arguments, string reply)
    {
        await using A2ATest test = await AskAsync(tool, arguments, 0);
        JsonElement asked = await test.SendAsync(test.Message("Go."));
        string before = (await test.Host.GetStateAsync(A2ATest.Ann, test.Workspace)).ToJson();
        foreach (Way way in Enum.GetValues<Way>())
        {
            JsonElement still = await test.SendAsync(test.Message(reply, taskId: A2ATest.IdOf(asked)), way);
            Assert.AreEqual(A2ATest.QuestionOf(asked), A2ATest.QuestionOf(still));
            Assert.StartsWith("A text does not answer this.", A2ATest.TextOf(still));
            Assert.AreNotEqual(
                asked.GetProperty("status").GetProperty("message").GetProperty("messageId").GetString(), still.GetProperty("status").GetProperty("message").GetProperty("messageId").GetString());

            // The same in the context, without the task, and in a stream.
            still = await test.SendAsync(test.Message(reply, A2ATest.ContextOf(asked)), way);
            Assert.AreEqual(A2ATest.IdOf(asked), A2ATest.IdOf(still));
            Assert.AreEqual(TaskStates.InputRequired, A2ATest.StateOf(still));
            JsonElement only = Assert.ContainsSingle(await test.StreamAsync(way, "SendStreamingMessage", test.Message(reply, taskId: A2ATest.IdOf(asked))));
            Assert.AreEqual(TaskStates.InputRequired, A2AStream.StateOf(only));
        }

        Assert.AreEqual(before, (await test.Host.GetStateAsync(A2ATest.Ann, test.Workspace)).ToJson());
    }

    [TestMethod]
    public async Task Text_AnswersAQuestionForOneText()
    {
        foreach (Way way in Enum.GetValues<Way>())
        {
            ChatScript script = new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(A2ATest.Call("call-1", "ask_user", AskOne)))
                .Turn(turn => turn.Expect(
                    "The model gets the text.",
                    request => request.Messages[^1].Contents.OfType<Microsoft.Extensions.AI.FunctionResultContent>().Any(result => result.Result!.ToString()!.Contains("Sales", StringComparison.Ordinal)))
                    .Respond("Done."));
            await using A2ATest test = await A2ATest.CreateAsync(script);
            JsonElement asked = await test.SendAsync(test.Message("Go."), way);
            JsonElement done = await test.SendAsync(test.Message("Sales \"and\" more", taskId: A2ATest.IdOf(asked)), way);
            Assert.AreEqual(TaskStates.Completed, A2ATest.StateOf(done), done.GetRawText());
            Assert.IsEmpty(test.Kit.Failures);
        }
    }

    [TestMethod]
    public async Task WrongAnswer_LeavesTheQuestionOpen()
    {
        await using A2ATest test = await AskAsync("apply_operations", Delete, 1);
        JsonElement asked = await test.SendAsync(test.Message("Delete it."));
        string id = A2ATest.IdOf(asked);
        string question = A2ATest.QuestionOf(asked);

        // One that does not fit the schema: the task says why and waits.
        JsonElement still = await test.SendAsync(test.Message([A2ATest.Answer(question, """{"approved":"yes"}""")], taskId: id));
        Assert.AreEqual(question, A2ATest.QuestionOf(still));
        Assert.AreNotEqual(A2ATest.TextOf(asked), A2ATest.TextOf(still));

        // One to something that nobody asked, and parts that are no answer.
        _ = await test.FailAsync(Way.Http, "SendMessage", test.Message([A2ATest.Answer("i_no", """{"approved":true}""")], taskId: id), A2AError.InvalidParams);
        foreach (string data in (string[])["1", "{}", """{"interactionId":7}""", $$$"""{"interactionId":"{{{question}}}"}""", $$$"""{"interactionId":"{{{question}}}","status":"approved"}"""])
        {
            var part = new JsonObject { ["data"] = JsonNode.Parse(data), ["mediaType"] = InteractionParts.ResponseType };
            _ = await test.FailAsync(Way.Rpc, "SendMessage", test.Message([part], taskId: id), A2AError.InvalidParams);
        }

        // An answer that names no task begins none.
        _ = await test.FailAsync(Way.Http, "SendMessage", test.Message([A2ATest.Answer(question, """{"approved":true}""")], A2ATest.ContextOf(asked)), A2AError.InvalidParams);
        _ = await test.FailAsync(Way.Http, "SendMessage", test.Message([A2ATest.Answer(question, """{"approved":true}""")], taskId: id), A2AError.TaskNotFound, A2ATest.Bob);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
        Assert.AreEqual(TaskStates.Completed, A2ATest.StateOf(await test.SendAsync(test.Message([A2ATest.Answer(question, """{"approved":true}""")], taskId: id))));
    }

    [TestMethod]
    public async Task Answer_ForAnotherTask_IsRefused_AndASecondOneDoesNothing()
    {
        ChatScript script = A2ATest.Delete().Turn(turn => turn.RespondWithFunctionCalls(A2ATest.Call("call-2", "apply_operations", Delete))).Respond("Done.");
        await using A2ATest test = await A2ATest.CreateAsync(script);
        using var file = new MemoryStream(A2ATest.Deck("One", "Two"));
        string other = (await test.Host.Workspaces.CreateFromStreamAsync(A2ATest.Ann, file, "Other")).Id;
        JsonElement first = await test.SendAsync(test.Message("Delete it."));
        JsonElement second = await test.SendAsync(test.Message([A2ATest.Text("Delete it.")], workspaceId: other));
        _ = await test.FailAsync(Way.Http, "SendMessage", Answer(first, second), A2AError.InvalidParams);
        _ = await test.FailAsync(Way.Rpc, "SendStreamingMessage", Answer(second, first), A2AError.InvalidParams);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync(other));

        // The same answer again finds a task that has ended.
        Assert.AreEqual(TaskStates.Completed, A2ATest.StateOf(await test.SendAsync(Answer(first, first))));
        _ = await test.FailAsync(Way.Http, "SendMessage", Answer(first, first), A2AError.UnsupportedOperation);
        CollectionAssert.AreEqual((string[])["Two"], await test.TitlesAsync());
        Assert.AreEqual(TaskStates.InputRequired, A2ATest.StateOf(await test.GetAsync(A2ATest.IdOf(second))));

        JsonObject Answer(JsonElement question, JsonElement task)
        {
            return test.Message([A2ATest.Answer(A2ATest.QuestionOf(question), """{"approved":true}""")], taskId: A2ATest.IdOf(task));
        }
    }

    [TestMethod]
    public async Task Answer_SentTwiceAtOnce_WorksOnce()
    {
        var model = new PacedChatClient();
        await using A2ATest test = await A2ATest.CreateAsync(
            A2ATest.Delete(), options => options with { ChatClientFactory = context => new FirstThenChatClient(options.ChatClientFactory(context), model) });
        JsonElement asked = await test.SendAsync(test.Message("Delete it."));
        JsonObject answer = test.Message([A2ATest.Answer(A2ATest.QuestionOf(asked), """{"approved":true}""")], taskId: A2ATest.IdOf(asked));
        await using A2AStream first = await test.OpenAsync(Way.Http, "SendStreamingMessage", answer);
        model.Say("Done.");
        _ = await first.UntilAsync(item => A2AStream.TextOf(item) is not null);
        await using A2AStream second = await test.OpenAsync(Way.Http, "SendStreamingMessage", answer.DeepClone().AsObject());
        Assert.AreEqual(TaskStates.Working, A2AStream.StateOf((await second.NextAsync())!.Value));
        model.Finish();
        Assert.AreEqual(TaskStates.Completed, A2AStream.StateOf((await first.ReadToEndAsync())[^1]));
        Assert.AreEqual(TaskStates.Completed, A2AStream.StateOf((await second.ReadToEndAsync())[^1]));
        CollectionAssert.AreEqual((string[])["Two"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task QuestionThatNobodyAnswers_EndsTheTask_AndTheTaskSaysWhy()
    {
        await using A2ATest test = await AskAsync("apply_operations", Delete, 0);
        JsonElement asked = await test.SendAsync(test.Message("Delete it."));
        test.Kit.Clock.Advance(test.Host.Options.Limits.InteractionTimeout);
        JsonElement ended = await test.WaitForAsync(A2ATest.IdOf(asked), TaskStates.Canceled);
        Assert.Contains("in time", A2ATest.TextOf(ended));
        _ = await test.FailAsync(
            Way.Http, "SendMessage", test.Message([A2ATest.Answer(A2ATest.QuestionOf(asked), """{"approved":true}""")], taskId: A2ATest.IdOf(asked)), A2AError.UnsupportedOperation);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    private static Task<A2ATest> AskAsync(string tool, string arguments, int answers)
    {
        ChatScript script = new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(A2ATest.Call("call-1", tool, arguments)));
        for (int i = 0; i < answers; i++)
        {
            _ = script.Respond("Done.");
        }

        return A2ATest.CreateAsync(script);
    }
}
